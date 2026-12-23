using CommerceCore.Application.Interfaces;
using CommerceCore.Domain.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;

namespace CommerceCore.Infrastructure.AI.Middleware
{
    public sealed class AuditLoggingChatClient(
    IChatClient innerClient,
    IServiceScopeFactory scopeFactory,
    IHttpContextAccessor httpContextAccessor,
    ILogger<AuditLoggingChatClient> logger) : DelegatingChatClient(innerClient)
    {
        // 1. اعتراض الطلبات العادية (Structured Outputs / Vision / Ping)
        public override async Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            var sw = Stopwatch.StartNew();
            var response = await base.GetResponseAsync(messages, options, cancellationToken);
            sw.Stop();

            var isCacheHit = response.AdditionalProperties?.TryGetValue("IsCacheHit", out var hitObj) == true
                && hitObj is true;

            await SaveAuditLogAsync(
                options: options,
                modelName: response.ModelId ?? options?.ModelId ?? "unknown",
                inputTokens: isCacheHit ? 0 : (int)(response.Usage?.InputTokenCount ?? 0),
                outputTokens: isCacheHit ? 0 : (int)(response.Usage?.OutputTokenCount ?? 0),
                latencyMs: (int)sw.ElapsedMilliseconds,
                isCacheHit: isCacheHit);

            return response;
        }

        // 2. اعتراض طلبات الـ Streaming (SignalR CopilotHub)
        public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var sw = Stopwatch.StartNew();
            string? modelId = options?.ModelId;
            int inputTokens = 0;
            int outputTokens = 0;
            bool isCacheHit = false;

            try
            {
                await foreach (var update in base.GetStreamingResponseAsync(messages, options, cancellationToken))
                {
                    if (!string.IsNullOrEmpty(update.ModelId))
                        modelId = update.ModelId;

                    if (update.AdditionalProperties?.TryGetValue("IsCacheHit", out var hitObj) == true
                        && hitObj is true)
                    {
                        isCacheHit = true;
                    }

                    // التوكنز في الـ Streaming بتيجي جوه UsageContent في آخر Chunk
                    var usage = update.Contents.OfType<UsageContent>().FirstOrDefault()?.Details;
                    if (usage is not null)
                    {
                        if (usage.InputTokenCount is > 0) inputTokens = (int)usage.InputTokenCount.Value;
                        if (usage.OutputTokenCount is > 0) outputTokens = (int)usage.OutputTokenCount.Value;
                    }

                    yield return update;
                }
            }
            finally
            {
                sw.Stop();
                // حتى لو المستخدم قطع الاتصال في النص، بنسجل الوقت والتكلفة اللي اتصرفت
                await SaveAuditLogAsync(
                    options: options,
                    modelName: modelId ?? "unknown",
                    inputTokens: isCacheHit ? 0 : inputTokens,
                    outputTokens: isCacheHit ? 0 : outputTokens,
                    latencyMs: (int)sw.ElapsedMilliseconds,
                    isCacheHit: isCacheHit);
            }
        }

        private async Task SaveAuditLogAsync(
            ChatOptions? options,
            string modelName,
            int inputTokens,
            int outputTokens,
            int latencyMs,
            bool isCacheHit)
        {
            try
            {
                var (tenantId, userId, featureName) = ResolveContext(options);
                if (tenantId == Guid.Empty) return; // تجاهل الطلبات اللي ملهاش Tenant (زي /api/ai/ping)

                // فتح Scope جديد لأن IChatClient Singleton بينما Repository/DbContext Scoped
                using var scope = scopeFactory.CreateScope();
                var auditRepo = scope.ServiceProvider.GetRequiredService<IAiAuditLogRepository>();
                var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

                var effectiveInputTokens = isCacheHit ? 0 : inputTokens;
                var effectiveOutputTokens = isCacheHit ? 0 : outputTokens;
                var estimatedCost = isCacheHit ? 0m : EstimateCostUsd(modelName, effectiveInputTokens, effectiveOutputTokens);

                var log = new AiAuditLog
                {
                    TenantId = tenantId,
                    UserId = userId,
                    FeatureName = featureName,
                    ModelName = modelName,
                    InputTokens = effectiveInputTokens,
                    OutputTokens = effectiveOutputTokens,
                    EstimatedCostUsd = estimatedCost,
                    LatencyMs = latencyMs,
                    IsCacheHit = isCacheHit,
                    CreatedAt = DateTime.UtcNow
                };

                await auditRepo.AddAsync(log, CancellationToken.None);
                await unitOfWork.SaveChangesAsync(CancellationToken.None);
            }
            catch (Exception ex)
            {
                // ممنوع فشل الـ Audit يوقّع الرد على المستخدم
                logger.LogWarning(ex, "Failed to persist AiAuditLog entry.");
            }
        }

        private (Guid TenantId, string UserId, string FeatureName) ResolveContext(ChatOptions? options)
        {
            var httpContext = httpContextAccessor.HttpContext;

            // 1. TenantId: من AdditionalProperties أولاً، ثم JWT claim "tenant_id"، وأخيراً Header X-Tenant-Id كـ fallback
            Guid tenantId = Guid.Empty;
            if (options?.AdditionalProperties?.TryGetValue("TenantId", out var tObj) == true && tObj is Guid g)
            {
                tenantId = g;
            }
            else if (httpContext?.User?.FindFirst("tenant_id")?.Value is string claimVal &&
                     Guid.TryParse(claimVal, out var claimTenantId))
            {
                tenantId = claimTenantId;
            }
            else if (httpContext?.Request.Headers.TryGetValue("X-Tenant-Id", out var headerVal) == true)
            {
                Guid.TryParse(headerVal.ToString(), out tenantId);
            }

            // 2. UserId: من JWT Claims أو "system"
            var userId = httpContext?.User?.FindFirst(ClaimTypes.Email)?.Value
                ?? httpContext?.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value
                ?? httpContext?.User?.FindFirst("sub")?.Value
                ?? httpContext?.User?.Identity?.Name
                ?? "dev-user";

            // 3. FeatureName: من AdditionalProperties أو مسار الـ Request
            var featureName = options?.AdditionalProperties?.TryGetValue("FeatureName", out var fObj) == true
                ? fObj?.ToString() ?? "Unknown"
                : httpContext?.Request.Path.Value ?? "GeneralAI";

            return (tenantId, userId, featureName);
        }

        /// <summary>
        /// Estimates the cost in U.S. dollars for processing the specified number of input and output tokens.
        /// </summary>
        /// <param name="modelName">The model name used to determine the token pricing rates.</param>
        /// <param name="inputTokens">The number of input tokens.</param>
        /// <param name="outputTokens">The number of output tokens.</param>
        /// <returns>The estimated cost in U.S. dollars, rounded to six decimal places.</returns>
        private static decimal EstimateCostUsd(string modelName, int inputTokens, int outputTokens)
        {
            var (inputPerMillion, outputPerMillion) = modelName.ToLowerInvariant() switch
            {
                var m when m.Contains("lite") => (0.075m, 0.30m),
                var m when m.Contains("flash") => (0.15m, 0.60m),
                _ => (0.30m, 1.20m)
            };

            var cost = (inputTokens / 1_000_000m * inputPerMillion)
                     + (outputTokens / 1_000_000m * outputPerMillion);

            return decimal.Round(cost, 6, MidpointRounding.AwayFromZero);
        }
    }
}
