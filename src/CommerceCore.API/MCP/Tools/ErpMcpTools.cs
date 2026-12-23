using CommerceCore.Application.Interfaces;
using CommerceCore.Infrastructure.AI.Agents;
using ModelContextProtocol.Server;
using System.ComponentModel;
using System.Text.Json;

namespace CommerceCore.API.MCP.Tools
{
    [McpServerToolType]
    public sealed class ErpMcpTools(
        IProductRepository productRepository,
        ISupplierRepository supplierRepository,
        ITenantRepository tenantRepository,
        McpTenantResolver mcpTenantResolver)
    {
        // WriteIndented = false عشان نوفر Tokens لما النتيجة تروح للـ LLM
        private static readonly JsonSerializerOptions CompactJsonOptions = new()
        {
            WriteIndented = false
        };

        [McpServerTool(Name = "get_low_stock_products", ReadOnly = true, Destructive = false, Idempotent = true)]
        [Description("Finds products in the active tenant's catalog that have low inventory (total stock across branches <= threshold or any branch below its reorder level). Returns SKU, name, unit price, total stock, and per-branch breakdown.")]
        public async Task<string> GetLowStockProductsAsync(
            [Description("Stock quantity threshold across branches. Pass 20 if not specified by the user.")]
        int threshold = 20,
            CancellationToken ct = default)
        {
            var tools = CreateErpReadTools(ct);
            var result = await tools.GetLowStockProductsAsync(threshold);
            return JsonSerializer.Serialize(result, CompactJsonOptions);
        }

        [McpServerTool(Name = "get_recent_invoice_discrepancies", ReadOnly = true, Destructive = false, Idempotent = true)]
        [Description("Retrieves recent supplier invoices and flagged price discrepancies/overcharges for the active tenant.")]
        public async Task<string> GetRecentInvoiceDiscrepanciesAsync(
            [Description("Maximum number of recent invoices to inspect (max 20). Pass 5 if not specified by the user.")]
        int limit = 5,
            CancellationToken ct = default)
        {
            var tools = CreateErpReadTools(ct);
            var result = await tools.GetRecentInvoiceDiscrepanciesAsync(limit);
            return JsonSerializer.Serialize(result, CompactJsonOptions);
        }



        [McpServerTool(Name = "get_product_stock_details", ReadOnly = true, Destructive = false, Idempotent = true)]
        [Description("Searches live ERP inventory by exact/partial SKU code, product name, or category keyword. Returns unit price, total stock across branches, reorder status, and per-branch quantities.")]
        public async Task<string> GetProductStockDetailsAsync(
        [Description("Exact or partial SKU (e.g., 'SKU-1042-PRO') OR a product name/category keyword (e.g., 'Chicken', 'Oil').")]
        string skuOrName,
        CancellationToken ct = default)
        {
            var tools = CreateErpReadTools(ct);
            var result = await tools.GetProductStockDetailsAsync(skuOrName);
            return JsonSerializer.Serialize(result, CompactJsonOptions);
        }



        [McpServerTool(Name = "get_supplier_price_agreements", ReadOnly = true, Destructive = false, Idempotent = true)]
        [Description("Queries active B2B supplier price agreements for the active tenant. Can filter by product SKU, product name, or supplier name—or return all active agreements when an empty string is passed.")]
        public async Task<string> GetSupplierPriceAgreementsAsync(
        [Description("Optional filter by product SKU, product name, or supplier name. Pass an empty string \"\" to return all active agreements.")]
        string skuOrSupplierName = "",
        CancellationToken ct = default)
        {
            var tools = CreateErpReadTools(ct);
            var result = await tools.GetSupplierPriceAgreementsAsync(skuOrSupplierName);
            return JsonSerializer.Serialize(result, CompactJsonOptions);
        }

        private ErpReadTools CreateErpReadTools(CancellationToken ct)
        {
            var tenantId = mcpTenantResolver.ResolveTenantId();
            return new ErpReadTools(
                productRepository,
                supplierRepository,
                tenantRepository,
                tenantId,
                ct);
        }
    }
}
