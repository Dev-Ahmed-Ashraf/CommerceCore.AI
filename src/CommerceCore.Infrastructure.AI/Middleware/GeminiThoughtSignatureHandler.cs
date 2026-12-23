using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CommerceCore.Infrastructure.AI.Middleware;

/// <summary>
/// HTTP DelegatingHandler bridge that preserves Gemini 3.x `thought_signature` metadata across
/// multi-turn Function/Tool Calling requests sent through the OpenAI-compatible endpoint.
///
/// WHY THIS HANDLER EXISTS:
/// 1. Gemini 3.x thinking/reasoning models attach an `extra_content` object (containing
///    `google.thought_signature`) to each item in `choices[*].message.tool_calls[*]` and require
///    that exact `extra_content` to be echoed back on Turn 2 when returning tool results.
///    Without it, Gemini rejects Turn 2 with:
///    `400 INVALID_ARGUMENT: Function call is missing a thought_signature`.
/// 2. The official `OpenAI` .NET SDK deserializes strongly-typed `ChatToolCall` objects and drops
///    non-standard fields like `extra_content`, so `FunctionInvokingChatClient` cannot forward it
///    through `IChatClient` / `ChatMessage` abstractions alone.
/// 3. SSE streaming responses (`text/event-stream`, used by SignalR CopilotHub) MUST be bypassed
///    without buffering so tokens continue streaming in real time with zero added latency.
/// </summary>
public sealed class GeminiThoughtSignatureHandler(HttpMessageHandler innerHandler)
    : DelegatingHandler(innerHandler)
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(10);
    private const int MaxCacheEntries = 2048;

    private sealed record CachedExtraContent(JsonNode ExtraContent, DateTimeOffset LastAccessedUtc);

    private readonly ConcurrentDictionary<string, CachedExtraContent> _cache = new(StringComparer.Ordinal);

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        await TryInjectThoughtSignaturesAsync(request, cancellationToken);

        var response = await base.SendAsync(request, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            return response;
        }

        // CRITICAL: Never buffer or inspect `text/event-stream` (SSE) responses so SignalR streaming stays instant.
        var mediaType = response.Content.Headers.ContentType?.MediaType;
        if (string.Equals(mediaType, "application/json", StringComparison.OrdinalIgnoreCase))
        {
            await TryCacheThoughtSignaturesAsync(response, response.Content.Headers.ContentType, cancellationToken);
        }

        return response;
    }

    private async Task TryInjectThoughtSignaturesAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        if (request.Content is null ||
            request.RequestUri?.AbsolutePath.Contains("chat/completions", StringComparison.OrdinalIgnoreCase) != true)
        {
            return;
        }

        var mediaType = request.Content.Headers.ContentType?.MediaType;
        if (!string.Equals(mediaType, "application/json", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var requestJson = await request.Content.ReadAsStringAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(requestJson))
        {
            return;
        }

        JsonNode? root;
        try
        {
            root = JsonNode.Parse(requestJson);
        }
        catch (JsonException)
        {
            return;
        }

        if (root?["messages"] is not JsonArray messages)
        {
            return;
        }

        var patched = false;
        foreach (var messageNode in messages)
        {
            if (messageNode is not JsonObject messageObj ||
                messageObj["tool_calls"] is not JsonArray toolCalls)
            {
                continue;
            }

            foreach (var toolCallNode in toolCalls)
            {
                if (toolCallNode is not JsonObject toolCallObj)
                {
                    continue;
                }

                var toolCallId = toolCallObj["id"]?.GetValue<string>();
                if (string.IsNullOrEmpty(toolCallId) || toolCallObj.ContainsKey("extra_content"))
                {
                    continue;
                }

                if (TryGetCachedExtraContent(toolCallId, out var extraContent) && extraContent is not null)
                {
                    toolCallObj["extra_content"] = extraContent;
                    patched = true;
                }
            }
        }

        if (patched)
        {
            request.Content = new StringContent(root.ToJsonString(), Encoding.UTF8, "application/json");
        }
    }

    private async Task TryCacheThoughtSignaturesAsync(
        HttpResponseMessage response,
        MediaTypeHeaderValue? originalContentType,
        CancellationToken cancellationToken)
    {
        if (!response.IsSuccessStatusCode)
        {
            return;
        }

        var originalContent = response.Content;
        var responseJson = await originalContent.ReadAsStringAsync(cancellationToken);

        try
        {
            if (JsonNode.Parse(responseJson) is JsonObject rootObj &&
                rootObj.TryGetPropertyValue("choices", out var choicesNode) &&
                choicesNode is JsonArray choices)
            {
                foreach (var choiceNode in choices)
                {
                    if (choiceNode is not JsonObject choiceObj ||
                        !choiceObj.TryGetPropertyValue("message", out var messageNode) ||
                        messageNode is not JsonObject messageObj ||
                        !messageObj.TryGetPropertyValue("tool_calls", out var toolCallsNode) ||
                        toolCallsNode is not JsonArray toolCalls)
                    {
                        continue;
                    }

                    foreach (var toolCallNode in toolCalls)
                    {
                        if (toolCallNode is not JsonObject toolCallObj ||
                            !toolCallObj.TryGetPropertyValue("id", out var idNode) ||
                            idNode is not JsonValue idValue ||
                            !idValue.TryGetValue<string>(out var toolCallId) ||
                            string.IsNullOrEmpty(toolCallId))
                        {
                            continue;
                        }

                        if (toolCallObj.TryGetPropertyValue("extra_content", out var extraContent) &&
                            extraContent is not null)
                        {
                            CacheExtraContent(toolCallId, extraContent);
                        }
                    }
                }
            }
        }
        catch (JsonException)
        {
            // Non-JSON or truncated payload; still restore content below so downstream sees the exact response.
        }
        finally
        {
            // Always replace response.Content so downstream System.ClientModel / OpenAI SDK can read the body cleanly.
            var encoding = ResolveEncoding(originalContentType?.CharSet);
            var mediaType = originalContentType?.MediaType ?? "application/json";
            var restoredContent = new StringContent(responseJson, encoding, mediaType);

            foreach (var header in originalContent.Headers)
            {
                if (string.Equals(header.Key, "Content-Type", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(header.Key, "Content-Length", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                restoredContent.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }

            response.Content = restoredContent;
        }
    }

    private void CacheExtraContent(string toolCallId, JsonNode extraContent)
    {
        var now = DateTimeOffset.UtcNow;

        if (_cache.Count >= MaxCacheEntries)
        {
            PruneCache(now);
        }

        _cache[toolCallId] = new CachedExtraContent(extraContent.DeepClone(), now);
    }

    private bool TryGetCachedExtraContent(string toolCallId, out JsonNode? extraContent)
    {
        var now = DateTimeOffset.UtcNow;
        if (_cache.TryGetValue(toolCallId, out var entry))
        {
            if (now - entry.LastAccessedUtc <= CacheTtl)
            {
                _cache[toolCallId] = entry with { LastAccessedUtc = now };
                extraContent = entry.ExtraContent.DeepClone();
                return true;
            }

            _cache.TryRemove(toolCallId, out _);
        }

        extraContent = null;
        return false;
    }

    private void PruneCache(DateTimeOffset now)
    {
        foreach (var kvp in _cache)
        {
            if (now - kvp.Value.LastAccessedUtc > CacheTtl)
            {
                _cache.TryRemove(kvp.Key, out _);
            }
        }

        if (_cache.Count < MaxCacheEntries)
        {
            return;
        }

        // If still at capacity after TTL sweep, evict oldest entries to keep memory strictly bounded.
        foreach (var oldest in _cache
            .OrderBy(kvp => kvp.Value.LastAccessedUtc)
            .Take(_cache.Count - MaxCacheEntries + 128))
        {
            _cache.TryRemove(oldest.Key, out _);
        }
    }

    private static Encoding ResolveEncoding(string? charSet)
    {
        if (string.IsNullOrWhiteSpace(charSet))
        {
            return Encoding.UTF8;
        }

        try
        {
            return Encoding.GetEncoding(charSet.Trim('"'));
        }
        catch (ArgumentException)
        {
            return Encoding.UTF8;
        }
    }
}
