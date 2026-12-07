using System.Runtime.CompilerServices;
using CommerceCore.Application.Common.Exceptions;
using CommerceCore.Application.Common.Options;
using CommerceCore.Application.Interfaces;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CommerceCore.Infrastructure.AI.Middleware;

/// <summary>
/// Per-tenant daily AI spend guardrail middleware.
///
/// WHY THIS SITS INSIDE <see cref="CachingChatClient"/> (between CachingChatClient and OpenAIChatClient):
/// Placing the budget guard inside CachingChatClient ensures that free Cache HITs are still served
/// even after a tenant exhausts its daily USD budget, while only billable cache-misses that would
/// hit Gemini are blocked with <see cref="AiBudgetExceededException"/> (HTTP 429).
/// </summary>
public sealed class TenantBudgetGuardChatClient(
    IChatClient innerClient,
    IServiceScopeFactory scopeFactory,
    IMemoryCache memoryCache,
    IOptions<AiGuardrailsOptions> guardrailsOptions,
    ILogger<TenantBudgetGuardChatClient> logger) : DelegatingChatClient(innerClient)
{
    public override async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        await EnforceDailyBudgetAsync(options, cancellationToken);
        return await base.GetResponseAsync(messages, options, cancellationToken);
    }

    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await EnforceDailyBudgetAsync(options, cancellationToken);

        await foreach (var update in base.GetStreamingResponseAsync(messages, options, cancellationToken))
        {
            yield return update;
        }
    }

    private async Task EnforceDailyBudgetAsync(ChatOptions? options, CancellationToken cancellationToken)
    {
        if (!TryGetTenantId(options, out var tenantId))
        {
            return;
        }

        var settings = guardrailsOptions.Value;
        var dailyLimitUsd = settings.DefaultDailyBudgetUsd;
        if (dailyLimitUsd <= 0m)
        {
            return;
        }

        var todaySpendUsd = await GetCachedTodaySpendAsync(tenantId, settings.BudgetCacheSeconds, cancellationToken);

        if (todaySpendUsd >= dailyLimitUsd)
        {
            logger.LogWarning(
                "Blocked AI request for Tenant '{TenantId}': today's spend ${TodaySpendUsd:F4} >= daily limit ${DailyLimitUsd:F2}.",
                tenantId,
                todaySpendUsd,
                dailyLimitUsd);

            throw new AiBudgetExceededException(tenantId, todaySpendUsd, dailyLimitUsd);
        }
    }

    private async Task<decimal> GetCachedTodaySpendAsync(
        Guid tenantId,
        int budgetCacheSeconds,
        CancellationToken cancellationToken)
    {
        // Why today's spend is cached briefly in memory:
        // Querying SQL SUM(EstimatedCostUsd) on every single LLM round-trip (especially during multi-step
        // tool calling) adds unnecessary database load. A short TTL (e.g., 30s) keyed by TenantId + UTC date
        // keeps SQL overhead near zero while still enforcing the daily budget within seconds.
        var cacheKey = $"ai:budget:spend:{tenantId:N}:{DateTime.UtcNow:yyyyMMdd}";

        if (budgetCacheSeconds > 0 && memoryCache.TryGetValue(cacheKey, out decimal cachedSpend))
        {
            return cachedSpend;
        }

        using var scope = scopeFactory.CreateScope();
        var auditRepo = scope.ServiceProvider.GetRequiredService<IAiAuditLogRepository>();
        var todaySpend = await auditRepo.GetTodaySpendUsdAsync(tenantId, cancellationToken);

        if (budgetCacheSeconds > 0)
        {
            memoryCache.Set(cacheKey, todaySpend, TimeSpan.FromSeconds(budgetCacheSeconds));
        }

        return todaySpend;
    }

    private static bool TryGetTenantId(ChatOptions? options, out Guid tenantId)
    {
        tenantId = Guid.Empty;
        if (options?.AdditionalProperties?.TryGetValue("TenantId", out var rawTenant) != true || rawTenant is null)
        {
            return false;
        }

        if (rawTenant is Guid guid)
        {
            tenantId = guid;
            return tenantId != Guid.Empty;
        }

        if (rawTenant is string str && Guid.TryParse(str, out var parsed))
        {
            tenantId = parsed;
            return tenantId != Guid.Empty;
        }

        return false;
    }
}
