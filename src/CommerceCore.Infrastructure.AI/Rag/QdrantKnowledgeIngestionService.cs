using System.Security.Cryptography;
using System.Text;
using CommerceCore.Application.Common.Behaviors;
using CommerceCore.Application.Common.Interfaces;
using CommerceCore.Application.DTOs;
using CommerceCore.Application.Interfaces.AI;
using CommerceCore.Infrastructure.AI.VectorStore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Qdrant.Client;
using Qdrant.Client.Grpc;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using static Qdrant.Client.Grpc.Conditions;

namespace CommerceCore.Infrastructure.AI.Rag;

/// <summary>
/// Phase 2 Document Ingestion Pipeline:
/// Extracts text (.pdf / .txt / .md) -> Smart Chunking -> Batch Gemini Embeddings -> Qdrant Upsert.
/// </summary>
public sealed class QdrantKnowledgeIngestionService(
    QdrantClient qdrantClient,
    QdrantCollectionInitializer collectionInitializer,
    IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator,
    ITenantAiCacheInvalidator cacheInvalidator,
    ILogger<QdrantKnowledgeIngestionService> logger) : IKnowledgeIngestionService
{
    private const int MaxChunkChars = 800;
    private const int OverlapChars = 150;
    private const int EmbeddingBatchSize = 20;

    /// <summary>
    /// Sentinel value stored in Qdrant when a document applies to all branches of a tenant.
    /// Why "ALL" instead of null/missing field?
    /// Qdrant keyword filters are significantly faster and simpler when querying an explicit indexed token:
    /// at search time for a specific branch (e.g., Cairo), we filter `branch_id IN [cairoGuid, "ALL"]`
    /// so the user retrieves both Cairo-specific SOPs AND company-wide tenant policies in one query.
    /// </summary>
    public const string AllBranchesSentinel = "ALL";

    public async Task<int> IngestDocumentAsync(
        KnowledgeDocumentIngestionRequest request,
        CancellationToken ct = default)
    {
        // 1. Extract plain text from PDF/TXT/MD stream (or fall back to RawText if provided)
        var extractedText = await ExtractTextAsync(request.FileStream, request.FileName, request.RawText, ct);

        if (string.IsNullOrWhiteSpace(extractedText))
        {
            throw new DomainRuleException(
                "No extractable text was found. Please upload a digital .pdf, .txt, or .md file with readable text.",
                400);
        }

        // 2. Split into overlapping paragraph/sentence-aware chunks
        var chunks = TextChunker.ChunkText(extractedText, MaxChunkChars, OverlapChars);
        if (chunks.Count == 0)
        {
            throw new DomainRuleException("Document text yielded zero indexable chunks after normalization.", 400);
        }

        logger.LogInformation(
            "Ingesting Document '{Title}' ({DocumentId}) for Tenant '{TenantId}': {Chars} chars -> {ChunkCount} chunks.",
            request.Title,
            request.DocumentId,
            request.TenantId,
            extractedText.Length,
            chunks.Count);

        // 3. Ensure Qdrant collection & multi-tenant payload indexes exist, and clear any prior chunks for this documentId
        await collectionInitializer.EnsureKnowledgeCollectionAsync(ct);
        await DeleteDocumentVectorsAsync(request.TenantId, request.DocumentId, ct);

        // 4. Batch Embedding Generation:
        // Why batch in groups of 20 instead of 1-by-1 or 1,000-at-once?
        // - Sending 1 chunk per HTTP call incurs massive network latency (100 chunks = 100 round-trips) and hits RPM rate limits.
        // - Sending an entire 200-page manual in a single request risks exceeding provider payload/batch limits or HTTP timeouts.
        // - Batching ~20 chunks strikes an optimal balance between throughput, memory footprint, and API quota safety.
        var embeddingOptions = new EmbeddingGenerationOptions
        {
            Dimensions = collectionInitializer.VectorDimensions
        };

        var points = new List<PointStruct>(chunks.Count);
        int globalChunkIndex = 0;

        foreach (var batch in chunks.Chunk(EmbeddingBatchSize))
        {
            var generatedEmbeddings = await embeddingGenerator.GenerateAsync(batch, embeddingOptions, ct);

            for (int i = 0; i < batch.Length; i++)
            {
                var chunkText = batch[i];
                var vector = generatedEmbeddings[i].Vector.ToArray();
                var pointId = CreateDeterministicPointId(request.DocumentId, globalChunkIndex);

                var point = new PointStruct
                {
                    Id = pointId,
                    Vectors = vector,
                    Payload =
                    {
                        ["tenant_id"] = request.TenantId.ToString(),
                        ["branch_id"] = request.BranchId?.ToString() ?? AllBranchesSentinel,
                        ["document_id"] = request.DocumentId.ToString(),
                        ["document_title"] = request.Title,
                        ["document_type"] = request.DocumentType,
                        ["chunk_index"] = globalChunkIndex,
                        ["text"] = chunkText
                    }
                };

                points.Add(point);
                globalChunkIndex++;
            }
        }

        // 5. Upsert all chunk points into Qdrant in a single atomic collection write
        await qdrantClient.UpsertAsync(
            collectionName: collectionInitializer.CollectionName,
            points: points,
            wait: true,
            cancellationToken: ct);

        // Invalidate cached RAG answers for this tenant so newly ingested SOPs take effect immediately
        cacheInvalidator.InvalidateTenantCache(request.TenantId);

        logger.LogInformation(
            "Successfully indexed {ChunkCount} vector chunks into Qdrant collection '{Collection}' for Document '{DocumentId}'.",
            points.Count,
            collectionInitializer.CollectionName,
            request.DocumentId);

        return points.Count;
    }

    public async Task DeleteDocumentVectorsAsync(
        Guid tenantId,
        Guid documentId,
        CancellationToken ct = default)
    {
        var exists = await qdrantClient.CollectionExistsAsync(collectionInitializer.CollectionName, ct);
        if (!exists)
        {
            return;
        }

        // Filter by BOTH tenant_id and document_id to enforce strict tenant isolation even on deletes
        var filter = MatchKeyword(QdrantCollectionInitializer.TenantIdPayloadField, tenantId.ToString())
                   & MatchKeyword(QdrantCollectionInitializer.DocumentIdPayloadField, documentId.ToString());

        await qdrantClient.DeleteAsync(
            collectionName: collectionInitializer.CollectionName,
            filter: filter,
            wait: true,
            cancellationToken: ct);

        // Invalidate cached RAG answers for this tenant so deleted documents are no longer served from cache
        cacheInvalidator.InvalidateTenantCache(tenantId);
    }

    private static async Task<string> ExtractTextAsync(
        Stream? fileStream,
        string fileName,
        string? fallbackRawText,
        CancellationToken ct)
    {
        if (fileStream is not null)
        {
            // Copy to a seekable MemoryStream if needed (PdfPig requires random-access seeking)
            MemoryStream? bufferedStream = null;
            Stream activeStream = fileStream;

            try
            {
                if (!fileStream.CanSeek)
                {
                    bufferedStream = new MemoryStream();
                    await fileStream.CopyToAsync(bufferedStream, ct);
                    bufferedStream.Position = 0;
                    activeStream = bufferedStream;
                }

                if (activeStream.Length > 0)
                {
                    var ext = Path.GetExtension(fileName)?.ToLowerInvariant() ?? string.Empty;

                    var extracted = ext switch
                    {
                        ".pdf" => ExtractPdfText(activeStream),
                        ".txt" or ".md" => await ExtractPlainTextAsync(activeStream, ct),
                        _ => throw new DomainRuleException(
                            $"Unsupported file format '{ext}'. Supported knowledge formats are .pdf, .txt, and .md.",
                            400)
                    };

                    if (!string.IsNullOrWhiteSpace(extracted))
                    {
                        return extracted;
                    }
                }
            }
            finally
            {
                if (bufferedStream is not null)
                {
                    await bufferedStream.DisposeAsync();
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(fallbackRawText))
        {
            return fallbackRawText;
        }

        throw new DomainRuleException(
            "Please attach a non-empty .pdf, .txt, or .md document (or supply raw text content) for ingestion.",
            400);
    }

    private static string ExtractPdfText(Stream seekablePdfStream)
    {
        seekablePdfStream.Position = 0;
        var sb = new StringBuilder();

        using var document = PdfDocument.Open(seekablePdfStream);
        foreach (var page in document.GetPages())
        {
            // ContentOrderTextExtractor reconstructs natural reading order & line breaks across blocks
            var pageText = ContentOrderTextExtractor.GetText(page);
            if (string.IsNullOrWhiteSpace(pageText))
            {
                pageText = page.Text;
            }

            if (!string.IsNullOrWhiteSpace(pageText))
            {
                if (sb.Length > 0)
                {
                    sb.Append("\n\n");
                }
                sb.Append(pageText);
            }
        }

        return sb.ToString();
    }

    private static async Task<string> ExtractPlainTextAsync(Stream stream, CancellationToken ct)
    {
        stream.Position = 0;
        using var reader = new StreamReader(
            stream,
            Encoding.UTF8,
            detectEncodingFromByteOrderMarks: true,
            bufferSize: 4096,
            leaveOpen: true);

        return await reader.ReadToEndAsync(ct);
    }

    /// <summary>
    /// Generates a deterministic UUID from (documentId, chunkIndex) so re-upserting the same chunk overwrites cleanly.
    /// </summary>
    private static Guid CreateDeterministicPointId(Guid documentId, int chunkIndex)
    {
        var inputBytes = Encoding.UTF8.GetBytes($"{documentId:N}:{chunkIndex}");
        var hash = MD5.HashData(inputBytes);
        return new Guid(hash);
    }
}
