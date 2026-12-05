using System.Text;
using CommerceCore.Application.DTOs;
using CommerceCore.Application.Interfaces.AI;
using CommerceCore.Infrastructure.AI.VectorStore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Qdrant.Client;
using Qdrant.Client.Grpc;
using static Qdrant.Client.Grpc.Conditions;

namespace CommerceCore.Infrastructure.AI.Rag;

/// <summary>
/// Production Phase 2 Grounded RAG Search Service backed by Qdrant + Gemini Embeddings &amp; Chat.
/// </summary>
public sealed class QdrantKnowledgeSearchService(
    QdrantClient qdrantClient,
    QdrantCollectionInitializer collectionInitializer,
    IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator,
    IChatClient chatClient,
    ILogger<QdrantKnowledgeSearchService> logger) : IKnowledgeSearchService
{
    private const ulong TopKLimit = 5;

    // Why ScoreThreshold = 0.55f?
    // Vector nearest-neighbor search ALWAYS returns up to K points even if the user asks a completely unrelated question.
    // Enforcing a 0.55 cosine similarity floor filters out weak/noisy chunks before they reach the LLM:
    // 1. Prevents hallucination caused by the LLM trying to "connect the dots" on irrelevant policy paragraphs.
    // 2. Enables a zero-LLM-cost short-circuit when 0 chunks pass the threshold, saving tokens and latency.
    private const float MinScoreThreshold = 0.55f;

    // Why Temperature = 0.1f for Grounded RAG?
    // Higher temperatures increase randomness in token sampling, which encourages creative extrapolation
    // and increases the risk of fabricating contract numbers, return days, or fee percentages.
    // A near-deterministic 0.1f keeps answers strictly anchored to the retrieved <context> while preserving natural grammar.
    public const float GroundedRagTemperature = 0.1f;

    private const int MaxCitationSnippetChars = 260;

    private const string GroundedSystemPrompt = """
        You are CommerceCore AI Policy & Contract Copilot, a strict enterprise RAG assistant.
        Follow these non-negotiable grounding rules:
        1. Answer EXCLUSIVELY using the numbered excerpts provided inside the <context>...</context> block.
        2. Reply in the EXACT SAME language as the user's question (Arabic if asked in Arabic, English if asked in English), even if the <context> documents are written in another language.
        3. Cite the supporting source(s) inline using bracketed numbers like [1], [2] that correspond to the <context> block numbers.
        4. If the <context> does not contain enough information to answer a specific detail, explicitly state that it is not mentioned in the company documents — NEVER invent policies, timelines, fees, or numbers.
        """;

    public Task<DocumentIndexingResultDto> IndexDocumentAsync(
        Guid documentId,
        CancellationToken cancellationToken = default)
    {
        // Document ingestion is handled by QdrantKnowledgeIngestionService (IKnowledgeIngestionService).
        return Task.FromResult(new DocumentIndexingResultDto(
            DocumentId: documentId,
            IsStubResult: false,
            IsIndexed: true,
            ChunksCreated: 0,
            Message: "Use IKnowledgeIngestionService.IngestDocumentAsync for full stream ingestion."));
    }

    public async Task<KnowledgeSearchResponseDto> SearchAsync(
        string query,
        Guid tenantId,
        Guid? branchId,
        CancellationToken cancellationToken = default)
    {
        var retrieval = await RetrieveContextAsync(query, tenantId, branchId, cancellationToken);

        // Step C — Hallucination Short-Circuit: 0 chunks above 0.55f -> skip LLM completely
        if (!retrieval.HasMatches)
        {
            return new KnowledgeSearchResponseDto(
                IsStubResult: false,
                PhaseNotice: retrieval.PhaseNotice,
                SynthesizedAnswer: retrieval.ShortCircuitAnswer,
                Citations: []);
        }

        // Step D — Grounded LLM Synthesis with FinOps Audit Metadata
        var messages = new List<ChatMessage>
        {
            new(ChatRole.System, retrieval.SystemPrompt),
            new(ChatRole.User, retrieval.UserPromptWithContext)
        };

        var options = new ChatOptions
        {
            Temperature = GroundedRagTemperature,
            AdditionalProperties = new AdditionalPropertiesDictionary
            {
                ["TenantId"] = tenantId,
                ["FeatureName"] = "RagKnowledgeSearch"
            }
        };

        var response = await chatClient.GetResponseAsync(messages, options, cancellationToken);

        return new KnowledgeSearchResponseDto(
            IsStubResult: false,
            PhaseNotice: retrieval.PhaseNotice,
            SynthesizedAnswer: response.Text,
            Citations: retrieval.Citations);
    }

    public async Task<KnowledgeRetrievalContextDto> RetrieveContextAsync(
        string query,
        Guid tenantId,
        Guid? branchId,
        CancellationToken cancellationToken = default)
    {
        // Step A — Embed the user's natural-language query into the exact 768-dim vector space as stored chunks
        var embeddingOptions = new EmbeddingGenerationOptions
        {
            Dimensions = collectionInitializer.VectorDimensions
        };

        var queryEmbeddings = await embeddingGenerator.GenerateAsync([query], embeddingOptions, cancellationToken);
        var queryVector = queryEmbeddings[0].Vector;

        // Step B — Qdrant Vector Search with Strict Multi-Tenant Pre-filtering:
        // Why Qdrant Pre-filtering instead of C# Post-filtering?
        // 1. Recall Accuracy: If Tenant A has 50 chunks and Tenant B has 50,000 chunks, fetching Top-5 globally
        //    and filtering in C# could return 5 chunks from Tenant B -> leaving Tenant A with 0 results!
        // 2. Security Isolation: Pre-filtering via Qdrant's Keyword Payload Indexes restricts HNSW graph traversal
        //    exclusively to points matching `tenant_id` BEFORE scoring vectors, guaranteeing zero cross-tenant leakage.
        await collectionInitializer.EnsureKnowledgeCollectionAsync(cancellationToken);
        var filter = BuildMultiTenantFilter(tenantId, branchId);

        var scoredPoints = await qdrantClient.QueryAsync(
            collectionName: collectionInitializer.CollectionName,
            query: queryVector.ToArray(),
            filter: filter,
            scoreThreshold: MinScoreThreshold,
            limit: TopKLimit,
            cancellationToken: cancellationToken);

        logger.LogInformation(
            "[RAG Phase 2] Qdrant search for Tenant '{TenantId}' (Branch='{BranchId}') matched {MatchCount} chunk(s) >= {Threshold}.",
            tenantId,
            branchId?.ToString() ?? "ALL",
            scoredPoints.Count,
            MinScoreThreshold);

        // Step C — Hallucination & Cost Short-Circuit when no chunks pass 0.55f
        if (scoredPoints.Count == 0)
        {
            var noMatchMessage = ContainsArabic(query)
                ? "لم يتم العثور على سياسة أو عقد أو وثيقة معتمدة مرتبطة بسؤالك ضمن مستندات هذه المنشأة أو الفرع. يُرجى التأكد من رفع الوثيقة المطلوبة وفهرستها في قاعدة المعرفة أولاً."
                : "No relevant company policy, contract, or catalog document was found for this tenant or branch matching your question. Please ensure the relevant document has been uploaded and indexed in the Knowledge Base.";

            return new KnowledgeRetrievalContextDto(
                HasMatches: false,
                SystemPrompt: GroundedSystemPrompt,
                UserPromptWithContext: string.Empty,
                ShortCircuitAnswer: noMatchMessage,
                PhaseNotice: "Phase 2 Grounded RAG — 0 chunks met similarity threshold (0.55); LLM skipped.",
                Citations: []);
        }

        // Step D — Assemble numbered <context> blocks and map real Qdrant citations
        var contextBuilder = new StringBuilder();
        contextBuilder.AppendLine("<context>");

        var citations = new List<KnowledgeCitationDto>(scoredPoints.Count);

        for (int i = 0; i < scoredPoints.Count; i++)
        {
            int citationNumber = i + 1;
            var point = scoredPoints[i];

            var docIdStr = GetPayloadString(point, QdrantCollectionInitializer.DocumentIdPayloadField);
            _ = Guid.TryParse(docIdStr, out var docId);

            var docTitle = GetPayloadString(point, "document_title", "Untitled Document");
            var docType = GetPayloadString(point, "document_type", "Policy");
            var chunkIndex = GetPayloadInt(point, "chunk_index");
            var chunkText = GetPayloadString(point, "text");

            contextBuilder
                .Append('[')
                .Append(citationNumber)
                .Append("] ")
                .Append(docTitle)
                .Append(" (")
                .Append(docType)
                .AppendLine("):")
                .AppendLine(chunkText)
                .AppendLine();

            citations.Add(new KnowledgeCitationDto(
                DocumentId: docId,
                DocumentTitle: $"[{citationNumber}] {docTitle}",
                FileName: $"{docId:N}#chunk-{chunkIndex}",
                DocumentType: docType,
                Snippet: CreateCleanSnippet(chunkText, MaxCitationSnippetChars),
                RelevanceScore: Math.Round(point.Score, 4)));
        }

        contextBuilder.AppendLine("</context>");
        contextBuilder.AppendLine();
        contextBuilder.Append("User Question: ").Append(query);

        return new KnowledgeRetrievalContextDto(
            HasMatches: true,
            SystemPrompt: GroundedSystemPrompt,
            UserPromptWithContext: contextBuilder.ToString(),
            ShortCircuitAnswer: string.Empty,
            PhaseNotice: $"Phase 2 Grounded RAG — Retrieved {citations.Count} verified chunk(s) from Qdrant.",
            Citations: citations);
    }

    private static Filter BuildMultiTenantFilter(Guid tenantId, Guid? branchId)
    {
        var filter = new Filter();

        // Mandatory tenant boundary — NEVER omitted
        filter.Must.Add(MatchKeyword(QdrantCollectionInitializer.TenantIdPayloadField, tenantId.ToString()));

        // Optional branch scope: include both global tenant-wide docs ("ALL") AND branch-specific docs
        if (branchId.HasValue)
        {
            var branchShouldFilter = new Filter();
            branchShouldFilter.Should.Add(MatchKeyword(
                QdrantCollectionInitializer.BranchIdPayloadField,
                QdrantKnowledgeIngestionService.AllBranchesSentinel));
            branchShouldFilter.Should.Add(MatchKeyword(
                QdrantCollectionInitializer.BranchIdPayloadField,
                branchId.Value.ToString()));

            filter.Must.Add(new Condition { Filter = branchShouldFilter });
        }

        return filter;
    }

    private static string GetPayloadString(ScoredPoint point, string key, string fallback = "")
    {
        if (point.Payload.TryGetValue(key, out var val) && !string.IsNullOrWhiteSpace(val.StringValue))
        {
            return val.StringValue;
        }
        return fallback;
    }

    private static int GetPayloadInt(ScoredPoint point, string key)
    {
        if (point.Payload.TryGetValue(key, out var val))
        {
            return (int)val.IntegerValue;
        }
        return 0;
    }

    private static string CreateCleanSnippet(string text, int maxChars)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var singleLine = text.Replace("\r\n", " ").Replace('\n', ' ').Trim();
        if (singleLine.Length <= maxChars)
        {
            return singleLine;
        }

        int lastSpace = singleLine.LastIndexOf(' ', maxChars);
        int cutAt = lastSpace > maxChars / 2 ? lastSpace : maxChars;
        return string.Concat(singleLine.AsSpan(0, cutAt).TrimEnd(), "…");
    }

    private static bool ContainsArabic(string text)
    {
        foreach (var ch in text)
        {
            if (ch >= 0x0600 && ch <= 0x06FF)
            {
                return true;
            }
        }
        return false;
    }
}
