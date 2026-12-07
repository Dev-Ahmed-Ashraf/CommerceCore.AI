using CommerceCore.Application.Common.Interfaces;
using CommerceCore.Application.Common.Options;
using CommerceCore.Application.Interfaces.AI;
using CommerceCore.Infrastructure.AI.Agents;
using CommerceCore.Infrastructure.AI.Caching;
using CommerceCore.Infrastructure.AI.Diagnostics;
using CommerceCore.Infrastructure.AI.Extraction;
using CommerceCore.Infrastructure.AI.Guardrails;
using CommerceCore.Infrastructure.AI.Middleware;
using CommerceCore.Infrastructure.AI.Rag;
using CommerceCore.Infrastructure.AI.VectorStore;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenAI;
using Qdrant.Client;
using System.ClientModel;
using System.ClientModel.Primitives;

namespace CommerceCore.Infrastructure.AI;

public static class DependencyInjection
{
    public static IServiceCollection AddAiInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var guardrailsSection = configuration.GetSection(AiGuardrailsOptions.SectionName);
        var guardrailsOptions = new AiGuardrailsOptions
        {
            DefaultDailyBudgetUsd = decimal.TryParse(guardrailsSection["DefaultDailyBudgetUsd"], out var budgetUsd)
                ? budgetUsd
                : 1.00m,
            BudgetCacheSeconds = int.TryParse(guardrailsSection["BudgetCacheSeconds"], out var cacheSec)
                ? cacheSec
                : 30,
            MaxRetries = int.TryParse(guardrailsSection["MaxRetries"], out var maxRetries)
                ? maxRetries
                : 2,
            RequestTimeoutSeconds = int.TryParse(guardrailsSection["RequestTimeoutSeconds"], out var timeoutSec)
                ? timeoutSec
                : 45
        };

        services.Configure<AiGuardrailsOptions>(opts =>
        {
            opts.DefaultDailyBudgetUsd = guardrailsOptions.DefaultDailyBudgetUsd;
            opts.BudgetCacheSeconds = guardrailsOptions.BudgetCacheSeconds;
            opts.MaxRetries = guardrailsOptions.MaxRetries;
            opts.RequestTimeoutSeconds = guardrailsOptions.RequestTimeoutSeconds;
        });
        services.AddSingleton(guardrailsOptions);
        services.AddMemoryCache();
        services.AddSingleton<ITenantAiCacheInvalidator, TenantAiCacheInvalidator>();

        services.AddScoped<IDocumentIntakeService, AiDocumentIntakeService>();
        services.AddScoped<IKnowledgeIngestionService, QdrantKnowledgeIngestionService>();
        services.AddScoped<IKnowledgeSearchService, QdrantKnowledgeSearchService>();
        services.AddScoped<IProductCatalogVectorService, QdrantProductCatalogVectorService>();
        services.AddScoped<IOperationsAgentService, LiveOperationsAgentService>();
        services.AddScoped<ISupplierNotificationService, SimulatedSupplierNotificationService>();
        services.AddScoped<IApprovalActionExecutor, ApprovalActionExecutor>();
        services.AddScoped<IAiGuardrailService, StubAiGuardrailService>();
        services.AddScoped<IAiDiagnosticsService, AiDiagnosticsService>();

        var apiKey = configuration["AiSettings:ApiKey"]
            ?? throw new InvalidOperationException("AiSettings:ApiKey is missing. Set it via dotnet user-secrets.");
        var endpoint = configuration["AiSettings:Endpoint"]
            ?? throw new InvalidOperationException("AiSettings:Endpoint is missing.");
        var chatModel = configuration["AiSettings:Model"]
            ?? throw new InvalidOperationException("AiSettings:Model is missing.");

        var embeddingModel = configuration["AiSettings:Embeddings:Model"]
            ?? configuration["Embeddings:Model"]
            ?? "gemini-embedding-001";
        var rawDims = configuration["AiSettings:Embeddings:Dimensions"]
            ?? configuration["Embeddings:Dimensions"];
        var embeddingDimensions = int.TryParse(rawDims, out var parsedDims) && parsedDims > 0
            ? parsedDims
            : 768;

        // Share a single thread-safe OpenAIClient pointing to Gemini's OpenAI-compatible endpoint
        // across both Chat Completions and Embedding Generation pipelines.
        // Wrap the HTTP transport with:
        // - GeminiThoughtSignatureHandler (outer): preserves Gemini 3.x `extra_content` (`google.thought_signature`)
        //   on tool calls across multi-turn function calling without buffering SSE streaming responses.
        // - GeminiTransientRetryHandler (inner): retries transient 429/502/503/504/HttpRequestException
        //   with exponential backoff while never retrying 400/401/403/404.
        services.AddSingleton(sp =>
        {
            var guardrails = sp.GetRequiredService<IOptions<AiGuardrailsOptions>>().Value;
            var retryLogger = sp.GetRequiredService<ILogger<GeminiTransientRetryHandler>>();

            var retryHandler = new GeminiTransientRetryHandler(
                new HttpClientHandler(),
                guardrails.MaxRetries,
                retryLogger);

            var geminiHttpClient = new HttpClient(new GeminiThoughtSignatureHandler(retryHandler))
            {
                Timeout = TimeSpan.FromSeconds(Math.Max(5, guardrails.RequestTimeoutSeconds))
            };

            return new OpenAIClient(
                new ApiKeyCredential(apiKey),
                new OpenAIClientOptions
                {
                    Endpoint = new Uri(endpoint),
                    Transport = new HttpClientPipelineTransport(geminiHttpClient)
                });
        });

        // 1. Chat Completion Pipeline (outermost -> innermost):
        // - FunctionInvokingChatClient (outermost, AllowConcurrentInvocation = false): executes C# AITools
        //   sequentially on the scoped DbContext.
        // - LoggingChatClient: structured request/response logging.
        // - AuditLoggingChatClient: wraps CachingChatClient so it logs BOTH cache misses (full tokens/cost)
        //   and cache hits (IsCacheHit = true, 0 tokens, $0.00 cost, ~1-15ms latency).
        // - CachingChatClient: intercepts cacheable non-tool, non-vision, tenant-scoped calls before budget check/Gemini.
        // - TenantBudgetGuardChatClient: sits INSIDE CachingChatClient so free cache hits still succeed
        //   even if a tenant's daily budget is exhausted, while billable cache-misses are blocked with HTTP 429.
        // - OpenAIChatClient (innermost): raw Gemini OpenAI-compatible transport.
        services.AddChatClient(sp =>
            sp.GetRequiredService<OpenAIClient>()
                .GetChatClient(chatModel)
                .AsIChatClient())
            .UseFunctionInvocation(configure: client =>
            {
                // EF Core DbContext (shared across scoped repositories in a single HTTP request) is NOT thread-safe.
                // Disabling concurrent tool invocation ensures multiple tool calls requested in a single Gemini turn
                // (e.g., low stock + supplier price agreements) execute sequentially on the same DbContext instance.
                client.AllowConcurrentInvocation = false;
            })
            .UseLogging()
            .Use((innerClient, sp) => new AuditLoggingChatClient(
                innerClient,
                sp.GetRequiredService<IServiceScopeFactory>(),
                sp.GetRequiredService<IHttpContextAccessor>(),
                sp.GetRequiredService<ILogger<AuditLoggingChatClient>>()))
            .Use((innerClient, sp) => new Middleware.CachingChatClient(
                innerClient,
                sp.GetRequiredService<IMemoryCache>(),
                sp.GetRequiredService<ITenantAiCacheInvalidator>(),
                sp.GetRequiredService<ILogger<Middleware.CachingChatClient>>()))
            .Use((innerClient, sp) => new TenantBudgetGuardChatClient(
                innerClient,
                sp.GetRequiredService<IServiceScopeFactory>(),
                sp.GetRequiredService<IMemoryCache>(),
                sp.GetRequiredService<IOptions<AiGuardrailsOptions>>(),
                sp.GetRequiredService<ILogger<TenantBudgetGuardChatClient>>()));

        // 2. Embedding Generator Pipeline (Phase 2: gemini-embedding-001 -> fixed 768-dim float vectors)
        // Passing defaultModelDimensions ensures callers receive 768-dim vectors matching Qdrant's HNSW schema.
        services.AddEmbeddingGenerator(sp =>
            sp.GetRequiredService<OpenAIClient>()
                .GetEmbeddingClient(embeddingModel)
                .AsIEmbeddingGenerator(defaultModelDimensions: embeddingDimensions))
            .UseLogging();

        // 3. Qdrant gRPC Vector Store Client & Collection Initializer (Singleton connection channel)
        // QdrantClient maintains an internal HTTP/2 gRPC channel pool, so registering it as a Singleton
        // avoids socket exhaustion and per-request TLS/HTTP2 handshake overhead.
        var qdrantHost = configuration["Qdrant:Host"] ?? "localhost";
        var qdrantGrpcPort = int.TryParse(configuration["Qdrant:GrpcPort"], out var parsedPort) && parsedPort > 0
            ? parsedPort
            : 6334;

        services.AddSingleton(_ => new QdrantClient(host: qdrantHost, port: qdrantGrpcPort));
        services.AddSingleton<QdrantCollectionInitializer>();

        return services;
    }
}
