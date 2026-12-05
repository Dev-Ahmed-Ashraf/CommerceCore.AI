using CommerceCore.Application.DTOs;
using CommerceCore.Application.Interfaces.AI;
using CommerceCore.Infrastructure.AI.VectorStore;
using Grpc.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace CommerceCore.Infrastructure.AI.Diagnostics;

/// <summary>
/// Diagnostic service verifying end-to-end Qdrant gRPC readiness and multilingual Gemini embeddings.
/// </summary>
public sealed class AiDiagnosticsService(
    QdrantCollectionInitializer collectionInitializer,
    IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator,
    IConfiguration configuration,
    ILogger<AiDiagnosticsService> logger) : IAiDiagnosticsService
{
    public async Task<EmbeddingPingResultDto> VerifyEmbeddingsAndVectorStoreAsync(
        CancellationToken cancellationToken = default)
    {
        // 1. Confirm Qdrant gRPC reachability and ensure collection + multi-tenant payload indexes exist.
        bool qdrantConnected;
        string qdrantStatus;

        try
        {
            var createdNew = await collectionInitializer.EnsureKnowledgeCollectionAsync(cancellationToken);
            qdrantConnected = true;
            qdrantStatus = createdNew
                ? "Connected (Created collection & tenant_id/branch_id payload indexes)"
                : "Connected (Collection & payload indexes verified)";
        }
        catch (RpcException ex)
        {
            logger.LogWarning(ex, "Qdrant gRPC server was not reachable during /api/ai/embedding-ping.");
            qdrantConnected = false;
            qdrantStatus = $"Unreachable ({ex.StatusCode}) — Start container via: docker compose up -d qdrant";
        }

        // 2. Define 3 test strings:
        //    [0] English return-policy question
        //    [1] Equivalent Egyptian Arabic return-policy question (zero lexical overlap, same semantic intent)
        //    [2] Unrelated electronics product title
        string[] testStrings =
        [
            "What is the return policy for opened boxes?",
            "لو عميل فتح الكرتونة وعايز يرجّع البضاعة، إيه السياسة؟",
            "Sony WH-1000XM5 wireless noise cancelling headphones"
        ];

        var expectedDimensions = collectionInitializer.VectorDimensions;
        var embeddingModel = configuration["AiSettings:Embeddings:Model"]
            ?? configuration["Embeddings:Model"]
            ?? "gemini-embedding-001";

        // Explicitly request 768 dimensions via EmbeddingGenerationOptions so gemini-embedding-001
        // outputs vectors matching the exact fixed dimensionality of our Qdrant collection.
        var options = new EmbeddingGenerationOptions
        {
            Dimensions = expectedDimensions
        };

        logger.LogInformation(
            "Generating {Dimensions}-dim embeddings with '{Model}' for {Count} diagnostic inputs...",
            expectedDimensions,
            embeddingModel,
            testStrings.Length);

        var embeddings = await embeddingGenerator.GenerateAsync(testStrings, options, cancellationToken);

        var vecEnglishPolicy = embeddings[0].Vector;
        var vecArabicPolicy = embeddings[1].Vector;
        var vecHeadphones = embeddings[2].Vector;

        // 3. Compute Cosine Similarity:
        //    - (1 vs 2) measures cross-lingual semantic alignment (English policy vs Arabic policy).
        //    - (1 vs 3) measures baseline separation against an unrelated product description.
        var similarPairScore = Math.Round(ComputeCosineSimilarity(vecEnglishPolicy.Span, vecArabicPolicy.Span), 4);
        var unrelatedPairScore = Math.Round(ComputeCosineSimilarity(vecEnglishPolicy.Span, vecHeadphones.Span), 4);

        return new EmbeddingPingResultDto(
            QdrantConnected: qdrantConnected,
            QdrantStatus: qdrantStatus,
            CollectionName: collectionInitializer.CollectionName,
            EmbeddingModel: embeddingModel,
            VectorLength: vecEnglishPolicy.Length,
            SimilarPairScore: similarPairScore,
            UnrelatedPairScore: unrelatedPairScore,
            TestInputs: testStrings);
    }

    /// <summary>
    /// Computes Cosine Similarity = (A · B) / (||A|| * ||B||), ranging from -1.0 to 1.0.
    /// </summary>
    private static double ComputeCosineSimilarity(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        if (a.Length != b.Length || a.Length == 0)
        {
            throw new ArgumentException("Vectors must be non-empty and have identical dimensions.");
        }

        double dotProduct = 0.0;
        double normA = 0.0;
        double normB = 0.0;

        for (int i = 0; i < a.Length; i++)
        {
            dotProduct += a[i] * b[i];
            normA += a[i] * a[i];
            normB += b[i] * b[i];
        }

        var denominator = Math.Sqrt(normA) * Math.Sqrt(normB);
        return denominator == 0.0 ? 0.0 : dotProduct / denominator;
    }
}
