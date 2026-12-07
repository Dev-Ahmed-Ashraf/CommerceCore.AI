using System.Net;
using Microsoft.Extensions.Logging;

namespace CommerceCore.Infrastructure.AI.Middleware;

/// <summary>
/// Lightweight HTTP resilience handler for transient Gemini API failures (429, 502, 503, 504,
/// or transient <see cref="HttpRequestException"/>) with exponential backoff (1s, 2s).
///
/// WHY 400 / 401 / 403 / 404 ARE NEVER RETRIED:
/// Client-side and auth errors (400 Bad Request, 401 Unauthorized, 403 Forbidden, 404 Not Found)
/// are deterministic failures—retrying them wastes quota, adds latency, and can trigger provider
/// abuse lockouts. Only transient server/rate-limit errors benefit from backoff retries.
/// </summary>
public sealed class GeminiTransientRetryHandler(
    HttpMessageHandler innerHandler,
    int maxRetries,
    ILogger<GeminiTransientRetryHandler> logger) : DelegatingHandler(innerHandler)
{
    private sealed record BufferedRequestBody(
        byte[] Bytes,
        IEnumerable<KeyValuePair<string, IEnumerable<string>>> Headers);

    private readonly int _maxRetries = Math.Max(0, maxRetries);

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        if (_maxRetries == 0)
        {
            return await base.SendAsync(request, cancellationToken);
        }

        // Buffer the outgoing request payload once so retries can reconstruct a fresh HttpContent
        // without touching or buffering the downstream response stream (preserving SSE streaming).
        var bufferedBody = await BufferRequestBodyAsync(request, cancellationToken);

        for (int attempt = 0; ; attempt++)
        {
            using var attemptRequest = CloneRequest(request, bufferedBody);

            try
            {
                var response = await base.SendAsync(attemptRequest, cancellationToken);

                if (!IsTransientStatusCode(response.StatusCode) || attempt >= _maxRetries)
                {
                    return response;
                }

                var delay = TimeSpan.FromSeconds(Math.Pow(2, attempt));
                logger.LogWarning(
                    "Transient HTTP {StatusCode} from Gemini ({Method} {Uri}). Retrying attempt {NextAttempt}/{MaxRetries} in {DelaySeconds}s.",
                    (int)response.StatusCode,
                    request.Method,
                    request.RequestUri,
                    attempt + 1,
                    _maxRetries,
                    delay.TotalSeconds);

                response.Dispose();
                await Task.Delay(delay, cancellationToken);
            }
            catch (HttpRequestException ex) when (attempt < _maxRetries && !cancellationToken.IsCancellationRequested)
            {
                var delay = TimeSpan.FromSeconds(Math.Pow(2, attempt));
                logger.LogWarning(
                    ex,
                    "Transient HttpRequestException calling Gemini ({Method} {Uri}). Retrying attempt {NextAttempt}/{MaxRetries} in {DelaySeconds}s.",
                    request.Method,
                    request.RequestUri,
                    attempt + 1,
                    _maxRetries,
                    delay.TotalSeconds);

                await Task.Delay(delay, cancellationToken);
            }
        }
    }

    private static bool IsTransientStatusCode(HttpStatusCode statusCode) => statusCode switch
    {
        HttpStatusCode.TooManyRequests => true,     // 429
        HttpStatusCode.BadGateway => true,          // 502
        HttpStatusCode.ServiceUnavailable => true,  // 503
        HttpStatusCode.GatewayTimeout => true,      // 504
        _ => false                                  // Never retry 400, 401, 403, 404, etc.
    };

    private static async Task<BufferedRequestBody?> BufferRequestBodyAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        if (request.Content is null)
        {
            return null;
        }

        var bytes = await request.Content.ReadAsByteArrayAsync(cancellationToken);
        var headers = request.Content.Headers
            .Select(h => new KeyValuePair<string, IEnumerable<string>>(h.Key, h.Value.ToArray()))
            .ToArray();

        return new BufferedRequestBody(bytes, headers);
    }

    private static HttpRequestMessage CloneRequest(HttpRequestMessage source, BufferedRequestBody? bufferedBody)
    {
        var clone = new HttpRequestMessage(source.Method, source.RequestUri)
        {
            Version = source.Version,
            VersionPolicy = source.VersionPolicy
        };

        foreach (var header in source.Headers)
        {
            clone.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        foreach (var option in source.Options)
        {
            clone.Options.TryAdd(option.Key, option.Value);
        }

        if (bufferedBody is not null)
        {
            var content = new ByteArrayContent(bufferedBody.Bytes);
            foreach (var header in bufferedBody.Headers)
            {
                content.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
            clone.Content = content;
        }

        return clone;
    }
}
