using CommerceCore.API.Services;
using CommerceCore.Application.DTOs;
using CommerceCore.Application.Interfaces;
using CommerceCore.Application.Interfaces.AI;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommerceCore.API.Controllers;

[ApiController]
[Route("api/ai")]
public sealed class AiDiagnosticsController(
    IAiDiagnosticsService aiDiagnosticsService,
    IProductCatalogVectorService productCatalogVectorService,
    ITenantRepository tenantRepository,
    IConfiguration configuration,
    IHostEnvironment hostEnvironment) : ControllerBase
{
    /// <summary>
    /// Phase 2 Step 1 Verification: Confirms Qdrant gRPC reachability, collection/index readiness,
    /// and 768-dim multilingual Gemini embedding similarity (English vs Arabic vs Unrelated).
    /// </summary>
    [AllowAnonymous]
    [HttpGet("embedding-ping")]
    public async Task<ActionResult<EmbeddingPingResultDto>> EmbeddingPing(CancellationToken ct)
    {
        if (!hostEnvironment.IsDevelopment() && !(User.Identity?.IsAuthenticated ?? false))
        {
            return Unauthorized();
        }

        var result = await aiDiagnosticsService.VerifyEmbeddingsAndVectorStoreAsync(ct);
        return Ok(result);
    }

    /// <summary>
    /// Phase 2 Step 4: Indexes SQL Server product catalog(s) into Qdrant ("commercecore_products").
    /// Syncs the specific tenant in the X-Tenant-Id header if passed, or all tenants when omitted.
    /// </summary>
    [AllowAnonymous]
    [HttpPost("sync-product-catalog")]
    public async Task<ActionResult<ProductCatalogSyncResponseDto>> SyncProductCatalog(CancellationToken ct)
    {
        if (!hostEnvironment.IsDevelopment() && !(User.Identity?.IsAuthenticated ?? false))
        {
            return Unauthorized();
        }

        var collectionName = configuration["Qdrant:ProductsCollectionName"] ?? "commercecore_products";
        var syncResults = new List<TenantCatalogSyncResultDto>();

        if (Request.Headers.TryGetValue(HttpTenantContext.TenantHeaderName, out var headerValues) &&
            Guid.TryParse(headerValues.FirstOrDefault(), out var specificTenantId) &&
            specificTenantId != Guid.Empty)
        {
            var tenant = await tenantRepository.GetByIdAsync(specificTenantId, ct);
            if (tenant is null)
            {
                return NotFound(new ProblemDetails
                {
                    Status = StatusCodes.Status404NotFound,
                    Title = "Tenant Not Found",
                    Detail = $"No tenant exists with ID '{specificTenantId}'."
                });
            }

            var indexedCount = await productCatalogVectorService.SyncTenantProductsAsync(tenant.Id, ct);
            syncResults.Add(new TenantCatalogSyncResultDto(tenant.Id, tenant.Name, indexedCount));
        }
        else
        {
            var allTenants = await tenantRepository.GetAllWithBranchesAsync(ct);
            foreach (var tenant in allTenants)
            {
                var indexedCount = await productCatalogVectorService.SyncTenantProductsAsync(tenant.Id, ct);
                syncResults.Add(new TenantCatalogSyncResultDto(tenant.Id, tenant.Name, indexedCount));
            }
        }

        return Ok(new ProductCatalogSyncResponseDto(
            CollectionName: collectionName,
            TotalProductsIndexed: syncResults.Sum(r => r.ProductsIndexed),
            Tenants: syncResults));
    }
}
