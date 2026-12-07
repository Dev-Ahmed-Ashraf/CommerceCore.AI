using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using CommerceCore.Application.Common.Interfaces;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace CommerceCore.Infrastructure.AI.Middleware;

/// <summary>
/// Multi-tenant AI response caching middleware that sits directly in front of the inner LLM client
/// and is wrapped by <see cref="AuditLoggingChatClient"/>.
///
/// Why <see cref="AuditLoggingChatClient"/> wraps <see cref="CachingChatClient"/>:
/// Placing AuditLoggingChatClient outside CachingChatClient lets it observe BOTH cache misses
/// (real Gemini calls with token usage + full latency) AND cache hits (intercepted here with
/// IsCacheHit = true, 0 tokens, $0.00 cost, and ~1-15ms latency) in a single FinOps audit trail.
/// </summary>
public sealed class CachingChatClient(
    IChatClient innerClient,
    IMemoryCache memoryCache,
    ITenantAiCacheInvalidator cacheInvalidator,
    ILogger<CachingChatClient> logger) : DelegatingChatClient(innerClient)
{
    private static readonly TimeSpan CacheSlidingExpiration = TimeSpan.FromMinutes(15);

    private sealed record CachedChatEntry(string Text, string? ModelId);

    public override async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var messageList = messages as IReadOnlyList<ChatMessage> ?? messages.ToList();

        if (!TryBuildCacheKey(messageList, options, out var cacheKey, out var tenantId, out var featureName))
        {
            return await base.GetResponseAsync(messageList, options, cancellationToken);
        }

        if (memoryCache.TryGetValue(cacheKey, out CachedChatEntry? cached) && cached is not null)
        {
            logger.LogDebug(
                "AI cache HIT (non-streaming) for Tenant '{TenantId}', Feature '{FeatureName}'.",
                tenantId,
                featureName);

            return new ChatResponse(new ChatMessage(ChatRole.Assistant, cached.Text))
            {
                ModelId = cached.ModelId ?? options?.ModelId,
                Usage = new UsageDetails
                {
                    InputTokenCount = 0,
                    OutputTokenCount = 0,
                    TotalTokenCount = 0
                },
                AdditionalProperties = new AdditionalPropertiesDictionary
                {
                    ["IsCacheHit"] = true
                }
            };
        }

        var response = await base.GetResponseAsync(messageList, options, cancellationToken);

        if (!string.IsNullOrWhiteSpace(response.Text))
        {
            var entry = new CachedChatEntry(
                response.Text,
                response.ModelId ?? options?.ModelId);

            memoryCache.Set(cacheKey, entry, new MemoryCacheEntryOptions
            {
                SlidingExpiration = CacheSlidingExpiration
            });
        }

        return response;
    }

    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var messageList = messages as IReadOnlyList<ChatMessage> ?? messages.ToList();

        if (!TryBuildCacheKey(messageList, options, out var cacheKey, out var tenantId, out var featureName))
        {
            await foreach (var update in base.GetStreamingResponseAsync(messageList, options, cancellationToken))
            {
                yield return update;
            }
            yield break;
        }

        if (memoryCache.TryGetValue(cacheKey, out CachedChatEntry? cached) && cached is not null)
        {
            logger.LogDebug(
                "AI cache HIT (streaming) for Tenant '{TenantId}', Feature '{FeatureName}'.",
                tenantId,
                featureName);

            yield return new ChatResponseUpdate(ChatRole.Assistant, cached.Text)
            {
                ModelId = cached.ModelId ?? options?.ModelId,
                AdditionalProperties = new AdditionalPropertiesDictionary
                {
                    ["IsCacheHit"] = true
                }
            };
            yield break;
        }

        var fullText = new StringBuilder();
        string? resolvedModelId = options?.ModelId;
        bool streamCompleted = false;

        await foreach (var update in base.GetStreamingResponseAsync(messageList, options, cancellationToken))
        {
            if (!string.IsNullOrEmpty(update.ModelId))
            {
                resolvedModelId = update.ModelId;
            }

            if (!string.IsNullOrEmpty(update.Text))
            {
                fullText.Append(update.Text);
            }

            yield return update;
        }

        streamCompleted = true;

        if (streamCompleted && !cancellationToken.IsCancellationRequested)
        {
            var text = fullText.ToString();
            if (!string.IsNullOrWhiteSpace(text))
            {
                memoryCache.Set(cacheKey, new CachedChatEntry(text, resolvedModelId), new MemoryCacheEntryOptions
                {
                    SlidingExpiration = CacheSlidingExpiration
                });
            }
        }
    }

    private bool TryBuildCacheKey(
        IReadOnlyList<ChatMessage> messages,
        ChatOptions? options,
        out string cacheKey,
        out Guid tenantId,
        out string featureName)
    {
        cacheKey = string.Empty;
        tenantId = Guid.Empty;
        featureName = string.Empty;

        // 1. NEVER cache tool-calling agent requests:
        //    Live ERP Operations Agents query real-time SQL state (stock levels, POs, supplier prices)
        //    and may propose write actions; serving stale cached answers would corrupt business decisions.
        if (options?.Tools is { Count: > 0 })
        {
            return false;
        }

        // 2. NEVER cache if TenantId is missing (strict multi-tenant isolation).
        if (!TryGetTenantId(options, out tenantId))
        {
            return false;
        }

        // 3. NEVER cache if caller explicitly opts out via AdditionalProperties["BypassCache"] = true.
        if (IsBypassCacheRequested(options))
        {
            return false;
        }

        // 4. NEVER cache Vision requests containing binary/image DataContent to avoid memory bloat.
        if (messages.Any(m => m.Contents.OfType<DataContent>().Any()))
        {
            return false;
        }

        featureName = options?.AdditionalProperties?.TryGetValue("FeatureName", out var featureObj) == true
            ? featureObj?.ToString()?.Trim() ?? string.Empty
            : string.Empty;

        var modelId = options?.ModelId ?? string.Empty;

        // Why TenantId + CacheVersion MUST be inside the SHA-256 key:
        // - TenantId guarantees cryptographic isolation so Tenant A can never receive Tenant B's answer
        //   even for identical prompts.
        // - CacheVersion (from ITenantAiCacheInvalidator) enables O(1) per-tenant invalidation whenever
        //   knowledge documents are uploaded or deleted, making stale entries unreachable immediately
        //   without scanning IMemoryCache or affecting other tenants.
        var cacheVersion = cacheInvalidator.GetTenantCacheVersion(tenantId);

        var keyBuilder = new StringBuilder(512);
        keyBuilder.Append("tenant=").Append(tenantId.ToString("N")).Append('|');
        keyBuilder.Append("ver=").Append(cacheVersion).Append('|');
        keyBuilder.Append("model=").Append(modelId.Trim().ToLowerInvariant()).Append('|');
        keyBuilder.Append("feature=").Append(featureName.ToLowerInvariant()).Append('|');

        for (int i = 0; i < messages.Count; i++)
        {
            var msg = messages[i];
            var role = msg.Role.Value.Trim().ToLowerInvariant();
            var normalizedText = (msg.Text ?? string.Empty).Trim().ToLowerInvariant();

            keyBuilder.Append('[').Append(i).Append(':').Append(role).Append('=').Append(normalizedText).Append(']');
        }

        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(keyBuilder.ToString()));
        cacheKey = $"ai:chat:{Convert.ToHexString(hashBytes)}";
        return true;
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

    private static bool IsBypassCacheRequested(ChatOptions? options)
    {
        if (options?.AdditionalProperties?.TryGetValue("BypassCache", out var bypassObj) != true || bypassObj is null)
        {
            return false;
        }

        return bypassObj is true
            || (bypassObj is string s && bool.TryParse(s, out var parsed) && parsed);
    }
}
