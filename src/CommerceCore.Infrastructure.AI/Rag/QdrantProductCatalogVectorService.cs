using CommerceCore.Application.DTOs;
using CommerceCore.Application.Interfaces;
using CommerceCore.Application.Interfaces.AI;
using CommerceCore.Domain.Entities;
using CommerceCore.Infrastructure.AI.VectorStore;
using Grpc.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Qdrant.Client;
using Qdrant.Client.Grpc;
using static Qdrant.Client.Grpc.Conditions;

namespace CommerceCore.Infrastructure.AI.Rag;

/// <summary>
/// Indexes tenant SQL product catalogs into Qdrant ("commercecore_products") and performs
/// cross-lingual semantic SKU resolution when customer messages omit explicit SKU codes.
/// </summary>
public sealed class QdrantProductCatalogVectorService(
    IProductRepository productRepository,
    QdrantClient qdrantClient,
    QdrantCollectionInitializer collectionInitializer,
    IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator,
    ILogger<QdrantProductCatalogVectorService> logger) : IProductCatalogVectorService
{
    private const int EmbeddingBatchSize = 20;

    public async Task<int> SyncTenantProductsAsync(Guid tenantId, CancellationToken ct = default)
    {
        await collectionInitializer.EnsureProductsCollectionAsync(ct);

        var products = await productRepository.GetByTenantWithStocksAsync(tenantId, null, ct);
        if (products.Count == 0)
        {
            logger.LogInformation("Tenant '{TenantId}' has 0 products to sync into Qdrant.", tenantId);
            return 0;
        }

        var embeddingOptions = new EmbeddingGenerationOptions
        {
            Dimensions = collectionInitializer.VectorDimensions
        };

        var points = new List<PointStruct>(products.Count);

        foreach (var batch in products.Chunk(EmbeddingBatchSize))
        {
            // Why NEVER embed or store UnitPrice or QuantityOnHand in Qdrant?
            // Prices, promotions, and branch inventory mutate continuously inside SQL Server ACID transactions.
            // Storing prices/stock in a vector DB creates dangerous stale-price bugs (or forces expensive re-embedding
            // on every sale). Instead, Qdrant stores ONLY static semantic identity (SKU, Name, Category, Description)
            // to resolve the ProductId, and C# always reads live UnitPrice & BranchStock from SQL Server!
            var semanticTexts = batch.Select(BuildSemanticProductText).ToArray();
            var generatedEmbeddings = await embeddingGenerator.GenerateAsync(semanticTexts, embeddingOptions, ct);

            for (int i = 0; i < batch.Length; i++)
            {
                var product = batch[i];
                var vector = generatedEmbeddings[i].Vector.ToArray();

                // Why use Product.Id directly as the Qdrant Point ID?
                // Idempotency: Qdrant's Upsert overwrites any existing point with the same UUID in-place.
                // Re-running catalog sync 50 times updates changed product descriptions cleanly with zero duplicates.
                var point = new PointStruct
                {
                    Id = product.Id,
                    Vectors = vector,
                    Payload =
                    {
                        [QdrantCollectionInitializer.TenantIdPayloadField] = tenantId.ToString(),
                        ["product_id"] = product.Id.ToString(),
                        ["sku"] = product.Sku,
                        ["name"] = product.Name
                    }
                };

                points.Add(point);
            }
        }

        await qdrantClient.UpsertAsync(
            collectionName: collectionInitializer.ProductsCollectionName,
            points: points,
            wait: true,
            cancellationToken: ct);

        logger.LogInformation(
            "Synced {Count} product vector(s) for Tenant '{TenantId}' into Qdrant collection '{Collection}'.",
            points.Count,
            tenantId,
            collectionInitializer.ProductsCollectionName);

        return points.Count;
    }

    public async Task<ProductSemanticMatch?> SearchBestMatchAsync(
        Guid tenantId,
        string itemDescription,
        float scoreThreshold = 0.60f,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(itemDescription))
        {
            return null;
        }

        try
        {
            await collectionInitializer.EnsureProductsCollectionAsync(ct);

            var embeddingOptions = new EmbeddingGenerationOptions
            {
                Dimensions = collectionInitializer.VectorDimensions
            };

            var queryEmbeddings = await embeddingGenerator.GenerateAsync([itemDescription], embeddingOptions, ct);
            var queryVector = queryEmbeddings[0].Vector.ToArray();

            // Strict multi-tenant pre-filter so a CairoTech WhatsApp message never matches a Delta Trading SKU
            var filter = new Filter();
            filter.Must.Add(MatchKeyword(QdrantCollectionInitializer.TenantIdPayloadField, tenantId.ToString()));

            var matches = await qdrantClient.QueryAsync(
                collectionName: collectionInitializer.ProductsCollectionName,
                query: queryVector,
                filter: filter,
                scoreThreshold: scoreThreshold,
                limit: 1,
                cancellationToken: ct);

            if (matches.Count == 0)
            {
                return null;
            }

            var top = matches[0];
            var productIdStr = top.Payload.TryGetValue("product_id", out var pidVal)
                ? pidVal.StringValue
                : top.Id.Uuid;

            if (!Guid.TryParse(productIdStr, out var productId))
            {
                return null;
            }

            var sku = top.Payload.TryGetValue("sku", out var skuVal)
                ? skuVal.StringValue
                : string.Empty;

            logger.LogInformation(
                "[Semantic SKU Match] '{RawItem}' -> SKU '{Sku}' (Score={Score:F4}) for Tenant '{TenantId}'.",
                itemDescription,
                sku,
                top.Score,
                tenantId);

            return new ProductSemanticMatch(productId, sku, top.Score);
        }
        catch (RpcException ex)
        {
            // Degrade gracefully if Qdrant container is temporarily offline so exact-SKU orders continue uninterrupted
            logger.LogWarning(
                ex,
                "Qdrant unreachable during semantic product fallback for '{ItemDescription}'. Returning null match.",
                itemDescription);
            return null;
        }
    }

    private static string BuildSemanticProductText(Product p)
        => $"SKU: {p.Sku} | Product Name: {p.Name} | Category: {p.Category} | Description: {p.Description}";
}
