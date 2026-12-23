using CommerceCore.Application.Interfaces;
using CommerceCore.Infrastructure.AI.Agents;
using ModelContextProtocol.Server;
using System.ComponentModel;
using System.Text.Json;

namespace CommerceCore.API.MCP.Tools
{
    [McpServerToolType]
    public sealed class ErpMcpWriteTools(
        IProductRepository productRepository,
        ISupplierRepository supplierRepository,
        ITenantRepository tenantRepository,
        IPendingAgentActionRepository pendingActionRepository,
        IUnitOfWork unitOfWork,
        McpTenantResolver tenantResolver,
        ILogger<ErpMcpWriteTools> logger)
    {
        private static readonly JsonSerializerOptions CompactJsonOptions = new()
        {
            WriteIndented = false
        };


        private static readonly HashSet<string> AllowedProposalRoles =
            new(StringComparer.OrdinalIgnoreCase) { "Admin", "BranchManager", "Manager" };

        private (bool IsAuthorized, McpUserContext? Context, string? ErrorJson) AuthorizeWriteAccess()
        {
            var ctx = tenantResolver.ResolveContext();

            if (!AllowedProposalRoles.Contains(ctx.Role))
            {
                logger.LogWarning(
                    "[MCP RBAC Blocked] User {UserId} with role '{Role}' attempted a write proposal for tenant {TenantId}.",
                    ctx.UserId, ctx.Role, ctx.TenantId);

                var error = JsonSerializer.Serialize(new
                {
                    Success = false,
                    Error = $"Forbidden: Role '{ctx.Role}' is not permitted to create ERP write proposals. Admin or BranchManager role is required."
                }, CompactJsonOptions);

                return (false, null, error);
            }

            return (true, ctx, null);
        }


        [McpServerTool(
            Name = "propose_purchase_order",
            ReadOnly = false,
            Destructive = false,
            Idempotent = false)]
        [Description("Creates a Pending Purchase Order proposal in the Manager Approval Queue using the active supplier contract price. Does NOT execute or send the PO—requires human approval in the dashboard.")]
        public async Task<string> ProposePurchaseOrderAsync(
            [Description("Exact product SKU code (e.g., 'SKU-1042-PRO').")]
        string sku,
            [Description("Positive integer quantity to order.")]
        int quantity,
            [Description("Target branch name (e.g., 'Cairo Branch', 'Alexandria Branch').")]
        string branchName,
            [Description("Concise business justification citing current stock vs reorder level and contracted supplier price.")]
        string reasoningSummary,
            CancellationToken ct = default)
        {
            var (isAuthorized, ctx, errorJson) = AuthorizeWriteAccess();
            if (!isAuthorized) return errorJson!;

            var writeTools = CreateWriteProposalTools(ct);
            var result = await writeTools.ProposePurchaseOrderAsync(
                sku,
                quantity,
                branchName,
                reasoningSummary);

            return JsonSerializer.Serialize(result, CompactJsonOptions);
        }

        [McpServerTool(
            Name = "propose_discrepancy_email",
            ReadOnly = false,
            Destructive = false,
            Idempotent = false)]
        [Description("Creates a Pending supplier invoice discrepancy dispute email proposal in the Manager Approval Queue and calculates the exact overcharge against the active contract price. Does NOT send the email directly—requires human manager approval in the dashboard.")]
        public async Task<string> ProposeDiscrepancyEmailAsync(
            [Description("Supplier invoice number exactly as printed (e.g., 'INV-NILE-2026-0891').")]
                string invoiceNumber,
                        [Description("Exact product SKU code billed on the invoice (e.g., 'SKU-1001-PRO').")]
                string sku,
                        [Description("Positive billed per-unit price shown on the invoice (single unit price, NOT the line total).")]
                double billedUnitPrice,
                        [Description("Positive integer quantity billed for this line item on the invoice.")]
                int quantity,
                        [Description("Concise business explanation of the price discrepancy (billed vs. agreed price) and the requested credit note.")]
                string reasoningSummary,
            CancellationToken ct = default)
        {
            var (isAuthorized, ctx, errorJson) = AuthorizeWriteAccess();
            if (!isAuthorized) return errorJson!;

            var writeTools = CreateWriteProposalTools(ct);
            var result = await writeTools.ProposeDiscrepancyEmailAsync(
                invoiceNumber,
                sku,
                billedUnitPrice,
                quantity,
                reasoningSummary);

            return JsonSerializer.Serialize(result, CompactJsonOptions);
        }


        private ErpWriteProposalTools CreateWriteProposalTools(CancellationToken ct)
        {
            var tenantId = tenantResolver.ResolveTenantId();

            return new ErpWriteProposalTools(
                productRepository,
                supplierRepository,
                tenantRepository,
                pendingActionRepository,
                unitOfWork,
                tenantId,
                trace => logger.LogInformation("[MCP HITL Proposal] {Trace}", trace),
                ct);
        }
    }
}
