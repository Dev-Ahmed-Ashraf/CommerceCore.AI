using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Qdrant.Client;
using Qdrant.Client.Grpc;

namespace CommerceCore.Infrastructure.AI.VectorStore;

/// <summary>
/// Ensures Qdrant vector collections and multi-tenant payload indexes exist before indexing or querying.
/// </summary>
public sealed class QdrantCollectionInitializer
{
    public const string TenantIdPayloadField = "tenant_id";
    public const string BranchIdPayloadField = "branch_id";
    public const string DocumentIdPayloadField = "document_id";

    private readonly QdrantClient _qdrantClient;
    private readonly ILogger<QdrantCollectionInitializer> _logger;
    private readonly string _knowledgeCollectionName;
    private readonly string _productsCollectionName;
    private readonly ulong _vectorDimensions;

    public string CollectionName => _knowledgeCollectionName;
    public string KnowledgeCollectionName => _knowledgeCollectionName;
    public string ProductsCollectionName => _productsCollectionName;
    public int VectorDimensions => (int)_vectorDimensions;

    public QdrantCollectionInitializer(
        QdrantClient qdrantClient,
        IConfiguration configuration,
        ILogger<QdrantCollectionInitializer> logger)
    {
        _qdrantClient = qdrantClient;
        _logger = logger;

        _knowledgeCollectionName = configuration["Qdrant:KnowledgeCollectionName"]
            ?? "commercecore_knowledge";

        // Why keep Products in a SEPARATE collection ("commercecore_products") from Policies ("commercecore_knowledge")?
        // 1. Different Granularity & Lifecycles: A policy PDF splits into dozens of 800-char narrative chunks,
        //    whereas each SKU maps 1-to-1 to a single structured catalog point updated via ERP catalog syncs.
        // 2. Different Query Semantics & Score Distributions: Short messy item phrases ("2 شاشة إل جي 27")
        //    have different cosine score distributions than full-sentence policy questions; isolating collections
        //    prevents policy paragraphs from polluting SKU resolution (and vice versa) while keeping each HNSW index compact.
        _productsCollectionName = configuration["Qdrant:ProductsCollectionName"]
            ?? "commercecore_products";

        // Vector dimensions MUST remain fixed (768) across the lifetime of each collection.
        var rawDims = configuration["AiSettings:Embeddings:Dimensions"]
            ?? configuration["Embeddings:Dimensions"];
        var configuredDims = int.TryParse(rawDims, out var parsedDims) && parsedDims > 0
            ? parsedDims
            : 768;

        _vectorDimensions = (ulong)configuredDims;
    }

    /// <summary>
    /// Ensures the knowledge/policies collection ("commercecore_knowledge") and its payload indexes exist.
    /// </summary>
    public async Task<bool> EnsureKnowledgeCollectionAsync(CancellationToken ct = default)
    {
        var exists = await _qdrantClient.CollectionExistsAsync(_knowledgeCollectionName, ct);

        if (!exists)
        {
            _logger.LogInformation(
                "Creating Qdrant knowledge collection '{CollectionName}' (Size={Dimensions}, Distance=Cosine)...",
                _knowledgeCollectionName,
                _vectorDimensions);

            await _qdrantClient.CreateCollectionAsync(
                collectionName: _knowledgeCollectionName,
                vectorsConfig: new VectorParams
                {
                    Size = _vectorDimensions,
                    Distance = Distance.Cosine
                },
                cancellationToken: ct);
        }

        await _qdrantClient.CreatePayloadIndexAsync(
            collectionName: _knowledgeCollectionName,
            fieldName: TenantIdPayloadField,
            schemaType: PayloadSchemaType.Keyword,
            cancellationToken: ct);

        await _qdrantClient.CreatePayloadIndexAsync(
            collectionName: _knowledgeCollectionName,
            fieldName: BranchIdPayloadField,
            schemaType: PayloadSchemaType.Keyword,
            cancellationToken: ct);

        await _qdrantClient.CreatePayloadIndexAsync(
            collectionName: _knowledgeCollectionName,
            fieldName: DocumentIdPayloadField,
            schemaType: PayloadSchemaType.Keyword,
            cancellationToken: ct);

        return !exists;
    }

    /// <summary>
    /// Ensures the semantic product catalog collection ("commercecore_products") and its tenant_id index exist.
    /// </summary>
    public async Task<bool> EnsureProductsCollectionAsync(CancellationToken ct = default)
    {
        var exists = await _qdrantClient.CollectionExistsAsync(_productsCollectionName, ct);

        if (!exists)
        {
            _logger.LogInformation(
                "Creating Qdrant product catalog collection '{CollectionName}' (Size={Dimensions}, Distance=Cosine)...",
                _productsCollectionName,
                _vectorDimensions);

            await _qdrantClient.CreateCollectionAsync(
                collectionName: _productsCollectionName,
                vectorsConfig: new VectorParams
                {
                    Size = _vectorDimensions,
                    Distance = Distance.Cosine
                },
                cancellationToken: ct);
        }

        // Fast O(1) multi-tenant pre-filtering so tenant A's WhatsApp order never matches tenant B's catalog
        await _qdrantClient.CreatePayloadIndexAsync(
            collectionName: _productsCollectionName,
            fieldName: TenantIdPayloadField,
            schemaType: PayloadSchemaType.Keyword,
            cancellationToken: ct);

        return !exists;
    }
}
