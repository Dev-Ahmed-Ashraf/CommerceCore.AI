using System.ComponentModel;
using CommerceCore.Application.Interfaces;
using Microsoft.Extensions.AI;

namespace CommerceCore.Infrastructure.AI.Agents;

/// <summary>
/// Per-request, tenant-isolated read-only ERP tools exposed to the Operations Agent via Microsoft.Extensions.AI.
///
/// SECURITY ARCHITECTURE — Why is `tenantId` bound in the C# constructor instead of a tool parameter?
/// Never trust an LLM with multi-tenant security boundaries: if `tenantId` were a tool argument, a crafted
/// prompt injection (e.g., "Check stock for tenant 22222222-...") could trick the model into querying another
/// company's private inventory or supplier contracts. Binding `tenantId` in C# from the authenticated request
/// makes cross-tenant data access impossible regardless of what the LLM generates.
///
/// GEMINI SCHEMA COMPATIBILITY — Why are all tool parameters non-nullable primitives without C# defaults?
/// Gemini's OpenAI-compatible endpoint (`v1beta/openai/chat/completions`) strictly validates function declarations
/// against OpenAPI 3.0 / Gemini Schema rules and rejects JSON Schema union type arrays such as
/// `"type": ["string", "null"]` (emitted for nullable C# types like `string?` or optional reference parameters)
/// with `HTTP 400 Bad Request`. Using non-nullable primitives (`int`, `string`) plus `SanitizeSchemaNodeForGemini`
/// guarantees scalar `"type"` values (`"integer"`, `"string"`) with zero unsupported keywords.
///
/// OPERATIONAL SAFETY — Why separate Read-Only Tools from Write Actions?
/// Read-only queries have zero side effects and can execute autonomously inside the agent's reasoning loop.
/// State-mutating ERP operations (creating POs, approving returns, emailing suppliers) carry financial/legal risk
/// and will be isolated behind Human-in-the-Loop (PendingAgentAction) approval gates in Phase 3 — Step 2.
/// </summary>
public sealed class ErpReadTools(
    IProductRepository productRepository,
    ISupplierRepository supplierRepository,
    ITenantRepository tenantRepository,
    Guid tenantId,
    CancellationToken ct)
{
    private readonly List<string> _executedTools = [];
    private int _callCounter;

    /// <summary>
    /// Ordered audit trace of every C# tool invoked by the LLM during this prompt execution.
    /// </summary>
    public IReadOnlyList<string> ExecutedTools => _executedTools;

    public IList<AITool> CreateAiTools() =>
    [
        GeminiToolFactory.Create(GetLowStockProductsAsync, "get_low_stock_products"),
        GeminiToolFactory.Create(GetProductStockDetailsAsync, "get_product_stock_details"),
        GeminiToolFactory.Create(GetSupplierPriceAgreementsAsync, "get_supplier_price_agreements"),
        GeminiToolFactory.Create(GetRecentInvoiceDiscrepanciesAsync, "get_recent_invoice_discrepancies")
    ];

    [Description("Finds products in the active tenant's catalog that have low inventory (total stock across branches <= threshold or any branch below its reorder level). Returns SKU, name, unit price, total stock, and per-branch breakdown.")]
    public async Task<object> GetLowStockProductsAsync(
        [Description("Stock quantity threshold across branches. Pass 20 if not specified by the user.")]
        int threshold)
    {
        var effectiveThreshold = threshold <= 0 ? 20 : threshold;
        var safeThreshold = Math.Clamp(effectiveThreshold, 1, 10_000);
        var currency = await GetTenantCurrencyAsync();
        var products = await productRepository.GetByTenantWithStocksAsync(tenantId, null, ct);

        var lowStockItems = products
            .Select(p =>
            {
                var totalStock = p.BranchStocks.Sum(bs => bs.QuantityOnHand);
                var anyBranchBelowReorder = p.BranchStocks.Any(bs => bs.IsLowStock);
                return new { Product = p, TotalStock = totalStock, AnyBranchBelowReorder = anyBranchBelowReorder };
            })
            .Where(x => x.TotalStock <= safeThreshold || x.AnyBranchBelowReorder)
            .OrderBy(x => x.TotalStock)
            .Select(x => new
            {
                x.Product.Sku,
                x.Product.Name,
                x.Product.Category,
                x.Product.UnitPrice,
                Currency = currency,
                x.TotalStock,
                AnyBranchBelowReorderLevel = x.AnyBranchBelowReorder,
                Branches = x.Product.BranchStocks.Select(bs => new
                {
                    BranchName = bs.Branch?.Name ?? "Warehouse",
                    bs.QuantityOnHand,
                    bs.ReorderLevel,
                    IsBelowReorderLevel = bs.IsLowStock
                }).ToList()
            })
            .ToList();

        RecordToolTrace($"get_low_stock_products(threshold={safeThreshold}) -> {lowStockItems.Count} item(s)");

        return new
        {
            ThresholdUsed = safeThreshold,
            Currency = currency,
            Count = lowStockItems.Count,
            Items = lowStockItems
        };
    }

    [Description("Searches live ERP inventory by exact/partial SKU code or product name/category. Returns exact stock per branch, reorder thresholds, and catalog unit price.")]
    public async Task<object> GetProductStockDetailsAsync(
        [Description("Exact SKU (e.g., 'SKU-1042-PRO', 'CT-GPU-4070') or partial product name/category keyword.")]
        string skuOrName)
    {
        var queryTerm = (skuOrName ?? string.Empty).Trim();
        var currency = await GetTenantCurrencyAsync();
        var matches = await productRepository.GetByTenantWithStocksAsync(tenantId, queryTerm, ct);

        var items = matches
            .Take(10)
            .Select(p => new
            {
                p.Sku,
                p.Name,
                p.Category,
                p.UnitPrice,
                Currency = currency,
                TotalStock = p.BranchStocks.Sum(bs => bs.QuantityOnHand),
                ReorderStatus = p.BranchStocks.Any(bs => bs.IsLowStock) ? "LOW_STOCK_ALERT" : "HEALTHY",
                Branches = p.BranchStocks.Select(bs => new
                {
                    BranchName = bs.Branch?.Name ?? "Warehouse",
                    Location = bs.Branch?.Location ?? "-",
                    bs.QuantityOnHand,
                    bs.ReorderLevel,
                    Status = bs.IsLowStock ? "BELOW_REORDER_LEVEL" : "OK"
                }).ToList()
            })
            .ToList();

        RecordToolTrace($"get_product_stock_details('{queryTerm}') -> {items.Count} match(es)");

        return new
        {
            SearchQuery = queryTerm,
            Currency = currency,
            MatchCount = items.Count,
            Products = items
        };
    }

    [Description("Queries active B2B supplier price agreements for the active tenant, filtered by SKU, product name, or supplier name, or returns all active agreements when an empty string is passed.")]
    public async Task<object> GetSupplierPriceAgreementsAsync(
        [Description("Product SKU or product name or supplier name to filter by, or empty string \"\" to return all active agreements.")]
        string skuOrSupplierName)
    {
        var filterTerm = (skuOrSupplierName ?? string.Empty).Trim();
        var currency = await GetTenantCurrencyAsync();
        var allAgreements = await supplierRepository.GetPriceAgreementsAsync(tenantId, null, ct);
        var now = DateTime.UtcNow;

        var active = allAgreements.Where(a => a.ValidUntil >= now);

        if (!string.IsNullOrWhiteSpace(filterTerm))
        {
            active = active.Where(a =>
                (a.Product?.Sku.Contains(filterTerm, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (a.Product?.Name.Contains(filterTerm, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (a.Supplier?.Name.Contains(filterTerm, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        var results = active
            .Select(a => new
            {
                SupplierName = a.Supplier?.Name ?? "Unknown Supplier",
                SupplierEmail = a.Supplier?.Email ?? string.Empty,
                PaymentTermsDays = a.Supplier?.PaymentTermsDays ?? 30,
                Sku = a.Product?.Sku ?? "-",
                ProductName = a.Product?.Name ?? "-",
                a.AgreedUnitPrice,
                CatalogSellPrice = a.Product?.UnitPrice ?? 0m,
                Currency = currency,
                ValidUntilDate = a.ValidUntil.ToString("yyyy-MM-dd")
            })
            .ToList();

        var filterLabel = string.IsNullOrWhiteSpace(filterTerm) ? "all" : $"'{filterTerm}'";
        RecordToolTrace($"get_supplier_price_agreements({filterLabel}) -> {results.Count} agreement(s)");

        return new
        {
            Filter = filterTerm,
            Currency = currency,
            ActiveAgreementCount = results.Count,
            Agreements = results
        };
    }

    [Description("Retrieves recent supplier invoices and flagged price discrepancies/overcharges for the active tenant.")]
    public async Task<object> GetRecentInvoiceDiscrepanciesAsync(
        [Description("Maximum number of recent invoices to inspect (max 20). Pass 5 if not specified by the user.")]
        int limit)
    {
        var effectiveLimit = limit <= 0 ? 5 : limit;
        var safeLimit = Math.Clamp(effectiveLimit, 1, 20);
        var currency = await GetTenantCurrencyAsync();
        var invoices = await supplierRepository.GetInvoicesAsync(tenantId, ct);

        var selected = invoices
            .OrderByDescending(i => i.TotalDiscrepancyAmount > 0m)
            .ThenByDescending(i => i.CreatedAt)
            .Take(safeLimit)
            .Select(inv => new
            {
                inv.InvoiceNumber,
                SupplierName = inv.Supplier?.Name ?? "Unknown Supplier",
                SupplierEmail = inv.Supplier?.Email ?? string.Empty,
                Status = inv.Status.ToString(),
                inv.TotalDiscrepancyAmount,
                Currency = currency,
                CreatedAtUtc = inv.CreatedAt.ToString("yyyy-MM-dd HH:mm"),
                FlaggedItems = inv.Items
                    .Where(item => item.DiscrepancyAmount != 0m || item.AgreedUnitPrice is null)
                    .Select(item => new
                    {
                        item.Sku,
                        item.Description,
                        item.Quantity,
                        item.BilledUnitPrice,
                        item.AgreedUnitPrice,
                        item.DiscrepancyAmount
                    })
                    .ToList()
            })
            .ToList();

        RecordToolTrace($"get_recent_invoice_discrepancies(limit={safeLimit}) -> {selected.Count} invoice(s)");

        return new
        {
            Currency = currency,
            InvoiceCount = selected.Count,
            TotalOverchargeAcrossListed = selected.Sum(x => x.TotalDiscrepancyAmount),
            Invoices = selected
        };
    }

    private async Task<string> GetTenantCurrencyAsync()
    {
        var tenant = await tenantRepository.GetByIdAsync(tenantId, ct);
        return tenant?.Currency ?? "EGP";
    }

    public void RecordToolTrace(string summary)
    {
        var step = Interlocked.Increment(ref _callCounter);
        _executedTools.Add($"[#{step}] {summary}");
    }
}
