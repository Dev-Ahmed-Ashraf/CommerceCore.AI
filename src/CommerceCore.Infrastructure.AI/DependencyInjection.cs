using CommerceCore.Application.Interfaces.AI;
using CommerceCore.Infrastructure.AI.Agents;
using CommerceCore.Infrastructure.AI.Diagnostics;
using CommerceCore.Infrastructure.AI.Extraction;
using CommerceCore.Infrastructure.AI.Guardrails;
using CommerceCore.Infrastructure.AI.Middleware;
using CommerceCore.Infrastructure.AI.Rag;
using CommerceCore.Infrastructure.AI.VectorStore;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenAI;
using Qdrant.Client;
using System.ClientModel;
using System.ClientModel.Primitives;

namespace CommerceCore.Infrastructure.AI;

public static class DependencyInjection
{
    public static IServiceCollection AddAiInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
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
        // Wrap the HTTP transport with GeminiThoughtSignatureHandler so Gemini 3.x `extra_content`
        // (`google.thought_signature`) on tool calls is preserved across multi-turn function calling
        // without buffering SSE streaming responses.
        var geminiHttpClient = new HttpClient(new GeminiThoughtSignatureHandler(new HttpClientHandler()));
        var sharedOpenAiClient = new OpenAIClient(
            new ApiKeyCredential(apiKey),
            new OpenAIClientOptions
            {
                Endpoint = new Uri(endpoint),
                Transport = new HttpClientPipelineTransport(geminiHttpClient)
            });

        // 1. Chat Completion Pipeline:
        // - UseFunctionInvocation() (outermost): automatically executes C# AITools requested by Gemini
        //   and loops tool results back until the final synthesized answer is produced.
        // - UseLogging() + AuditLoggingChatClient (innermost): intercepts EVERY individual LLM HTTP round-trip
        //   (including multi-step tool planning turns) so AI Ops tracks exact token usage and cost.
        services.AddChatClient(_ =>
            sharedOpenAiClient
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
                sp.GetRequiredService<ILogger<AuditLoggingChatClient>>()));

        // 2. Embedding Generator Pipeline (Phase 2: gemini-embedding-001 -> fixed 768-dim float vectors)
        // Passing defaultModelDimensions ensures callers receive 768-dim vectors matching Qdrant's HNSW schema.
        services.AddEmbeddingGenerator(_ =>
            sharedOpenAiClient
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
