using CommerceCore.Application.DTOs;

namespace CommerceCore.Application.Interfaces.AI;

/// <summary>
/// Phase 1 AI Contract: Document Vision Extraction and Unstructured Order Parsing.
/// </summary>
public interface IDocumentIntakeService
{
    Task<ExtractedSupplierInvoiceDto> ExtractSupplierInvoiceAsync(
        Stream fileStream,
        string fileName,
        Guid tenantId,
        CancellationToken cancellationToken = default);

    Task<ParsedOrderDraftDto> ParseOrderMessageAsync(
        string rawMessage,
        Guid tenantId,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Phase 2 AI Contract: Document Chunking, Hybrid Vector/BM25 Indexing, and Reranked Search.
/// </summary>
public interface IKnowledgeSearchService
{
    Task<DocumentIndexingResultDto> IndexDocumentAsync(
        Guid documentId,
        CancellationToken cancellationToken = default);

    Task<KnowledgeSearchResponseDto> SearchAsync(
        string query,
        Guid tenantId,
        Guid? branchId,
        CancellationToken cancellationToken = default);

    Task<KnowledgeRetrievalContextDto> RetrieveContextAsync(
        string query,
        Guid tenantId,
        Guid? branchId,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Phase 2 Ingestion Contract: Extracts text from uploaded documents (.pdf, .txt, .md),
/// splits into overlapping semantic chunks, embeds via Gemini, and upserts into Qdrant.
/// </summary>
public interface IKnowledgeIngestionService
{
    Task<int> IngestDocumentAsync(
        KnowledgeDocumentIngestionRequest request,
        CancellationToken ct = default);

    Task DeleteDocumentVectorsAsync(
        Guid tenantId,
        Guid documentId,
        CancellationToken ct = default);
}

/// <summary>
/// Phase 2 Semantic Product Catalog Contract: Indexes tenant SQL product catalogs into Qdrant
/// and resolves fuzzy/multilingual product descriptions (e.g., WhatsApp orders without SKU codes).
/// </summary>
public interface IProductCatalogVectorService
{
    Task<int> SyncTenantProductsAsync(
        Guid tenantId,
        CancellationToken ct = default);

    Task<ProductSemanticMatch?> SearchBestMatchAsync(
        Guid tenantId,
        string itemDescription,
        float scoreThreshold = 0.60f,
        CancellationToken ct = default);
}

/// <summary>
/// Phase 3 AI Contract: Agentic Operations Orchestrator with MCP Tooling and Human-in-the-Loop.
/// </summary>
public interface IOperationsAgentService
{
    Task<AgentExecutionResultDto> ExecutePromptAsync(
        string prompt,
        Guid tenantId,
        string userRole,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Phase 4 AI Contract: Input Sanitization, Prompt Injection Detection, and Policy Guardrails.
/// </summary>
public interface IAiGuardrailService
{
    Task<GuardrailValidationResultDto> ValidateInputAsync(
        string input,
        string userRole,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Diagnostics contract for verifying Vector Store connectivity and Embedding model health.
/// Keeps Qdrant &amp; Microsoft.Extensions.AI types strictly encapsulated inside Infrastructure.AI.
/// </summary>
public interface IAiDiagnosticsService
{
    Task<EmbeddingPingResultDto> VerifyEmbeddingsAndVectorStoreAsync(
        CancellationToken cancellationToken = default);
}
