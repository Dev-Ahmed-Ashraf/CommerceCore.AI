using System.ComponentModel;
using System.Text.Json;
using CommerceCore.Application.Interfaces;
using CommerceCore.Domain.Entities;
using CommerceCore.Domain.Enums;
using Microsoft.Extensions.AI;

namespace CommerceCore.Infrastructure.AI.Agents;

/// <summary>
/// Per-request, tenant-isolated Human-in-the-Loop (HITL) write-proposal tools for the Operations Agent.
///
/// WHY WRITE TOOLS ONLY CREATE `Pending` PROPOSALS (HUMAN-IN-THE-LOOP):
/// State-mutating ERP operations (issuing Purchase Orders or sending supplier dispute emails) carry direct
/// financial and legal consequences. Allowing an autonomous LLM to commit them directly is unsafe.
/// Instead, these tools insert a `Pending` row into `PendingAgentActions`, which a human BranchManager
/// or Admin must explicitly Approve or Reject in the Approval Queue before downstream execution.
///
/// WHY PRICES &amp; TOTALS ARE CALCULATED DETERMINISTICALLY IN C#:
/// LLMs are probabilistic and can miscalculate multiplications or hallucinate contract prices.
/// We look up the authoritative `SupplierPriceAgreement` in SQL Server and compute `estimatedTotal`
/// and `totalOvercharge` in C# decimal arithmetic.
///
/// WHY PARAMETERS ARE NON-NULLABLE PRIMITIVES:
/// Gemini's OpenAI-compatible endpoint rejects JSON Schema union types (`["string", "null"]`) and complex
/// nested object schemas with `HTTP 400 Bad Request`. Non-nullable primitives (`string`, `int`, `double`)
/// passed through `GeminiToolFactory` guarantee 100% schema compatibility.
/// </summary>
public sealed class ErpWriteProposalTools(
    IProductRepository productRepository,
    ISupplierRepository supplierRepository,
    ITenantRepository tenantRepository,
    IPendingAgentActionRepository pendingActionRepository,
    IUnitOfWork unitOfWork,
    Guid tenantId,
    Action<string> recordToolTrace,
    CancellationToken ct)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public IList<AITool> CreateAiTools() =>
    [
        GeminiToolFactory.Create(ProposePurchaseOrderAsync, "propose_purchase_order"),
        GeminiToolFactory.Create(ProposeDiscrepancyEmailAsync, "propose_discrepancy_email")
    ];

    [Description("Creates a Pending Purchase Order proposal in the Manager Approval Queue using the tenant's active supplier contract price. Never executes the PO directly.")]
    public async Task<object> ProposePurchaseOrderAsync(
        [Description("Exact product SKU code (e.g., 'SKU-1042-PRO', 'CT-GPU-4070').")]
        string sku,
        [Description("Positive integer quantity to order.")]
        int quantity,
        [Description("Target branch name (e.g., 'Cairo Branch', 'Alexandria Branch').")]
        string branchName,
        [Description("Concise business justification citing current stock vs reorder threshold and contract price.")]
        string reasoningSummary)
    {
        var cleanSku = (sku ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(cleanSku))
        {
            return new { Success = false, Error = "SKU is required to propose a purchase order." };
        }

        if (quantity <= 0)
        {
            return new { Success = false, Error = "Order quantity must be greater than zero." };
        }

        var product = await productRepository.GetBySkuAsync(tenantId, cleanSku, ct);
        if (product is null)
        {
            return new { Success = false, Error = $"Product '{cleanSku}' was not found in the active tenant catalog." };
        }

        var now = DateTime.UtcNow;
        var agreements = await supplierRepository.GetPriceAgreementsAsync(tenantId, null, ct);
        var agreement = agreements
            .Where(a => a.ProductId == product.Id && a.ValidUntil >= now)
            .OrderBy(a => a.AgreedUnitPrice)
            .FirstOrDefault();

        if (agreement is null)
        {
            return new { Success = false, Error = $"No active supplier price agreement exists for SKU '{product.Sku}'." };
        }

        var tenant = await tenantRepository.GetByIdAsync(tenantId, ct);
        var currency = tenant?.Currency ?? "EGP";
        var matchedBranch = tenant?.Branches.FirstOrDefault(b =>
            b.Name.Contains((branchName ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase));
        var resolvedBranchName = matchedBranch?.Name ?? (string.IsNullOrWhiteSpace(branchName) ? "Main Warehouse" : branchName.Trim());

        var estimatedTotal = Math.Round(quantity * agreement.AgreedUnitPrice, 2);
        var supplierName = agreement.Supplier?.Name ?? "Contract Supplier";

        var payloadJson = JsonSerializer.Serialize(new
        {
            supplier = supplierName,
            branch = resolvedBranchName,
            items = new[]
            {
                new
                {
                    sku = product.Sku,
                    productName = product.Name,
                    qty = quantity,
                    agreedUnitPrice = agreement.AgreedUnitPrice
                }
            },
            estimatedTotal,
            currency,
            paymentTermsDays = agreement.Supplier?.PaymentTermsDays ?? 30
        }, JsonOptions);

        var action = new PendingAgentAction
        {
            TenantId = tenantId,
            RequestedByUserId = "copilot-inventory-agent",
            ActionType = AgentActionType.CreatePurchaseOrder,
            PayloadJson = payloadJson,
            ReasoningSummary = string.IsNullOrWhiteSpace(reasoningSummary)
                ? $"Proposed replenishment PO for {quantity}x {product.Sku} at {resolvedBranchName}."
                : reasoningSummary.Trim(),
            Status = AgentActionStatus.Pending,
            CreatedAt = DateTime.UtcNow
        };

        await pendingActionRepository.AddAsync(action, ct);
        await unitOfWork.SaveChangesAsync(ct);

        recordToolTrace($"propose_purchase_order({product.Sku}, qty={quantity}, total={estimatedTotal:N2} {currency}) -> Pending {action.Id}");

        return new
        {
            Success = true,
            ProposalId = action.Id,
            Status = action.Status.ToString(),
            ActionType = action.ActionType.ToString(),
            Supplier = supplierName,
            Branch = resolvedBranchName,
            Sku = product.Sku,
            ProductName = product.Name,
            Quantity = quantity,
            AgreedUnitPrice = agreement.AgreedUnitPrice,
            EstimatedTotal = estimatedTotal,
            Currency = currency,
            Message = $"Purchase Order proposal {action.Id} created and queued as Pending for Manager Approval. Total: {estimatedTotal:N2} {currency}."
        };
    }

    [Description("Creates a Pending supplier invoice discrepancy dispute email proposal in the Manager Approval Queue. Never sends the email directly.")]
    public async Task<object> ProposeDiscrepancyEmailAsync(
        [Description("Supplier invoice number (e.g., 'INV-NILE-2026-0891').")]
        string invoiceNumber,
        [Description("Exact product SKU billed on the invoice.")]
        string sku,
        [Description("Billed unit price shown on the supplier invoice.")]
        double billedUnitPrice,
        [Description("Billed quantity on the invoice line item.")]
        int quantity,
        [Description("Concise explanation of the price discrepancy and requested credit note.")]
        string reasoningSummary)
    {
        var cleanInvoice = (invoiceNumber ?? string.Empty).Trim();
        var cleanSku = (sku ?? string.Empty).Trim();

        if (string.IsNullOrEmpty(cleanInvoice) || string.IsNullOrEmpty(cleanSku))
        {
            return new { Success = false, Error = "Both invoiceNumber and sku are required." };
        }

        if (quantity <= 0 || billedUnitPrice <= 0)
        {
            return new { Success = false, Error = "Quantity and billedUnitPrice must be greater than zero." };
        }

        var now = DateTime.UtcNow;
        var agreements = await supplierRepository.GetPriceAgreementsAsync(tenantId, null, ct);
        var agreement = agreements
            .Where(a => a.ValidUntil >= now &&
                        (a.Product?.Sku.Equals(cleanSku, StringComparison.OrdinalIgnoreCase) ?? false))
            .OrderBy(a => a.AgreedUnitPrice)
            .FirstOrDefault();

        if (agreement is null)
        {
            return new { Success = false, Error = $"No active supplier price agreement found for SKU '{cleanSku}'." };
        }

        var tenant = await tenantRepository.GetByIdAsync(tenantId, ct);
        var currency = tenant?.Currency ?? "EGP";
        var billedDecimal = Math.Round((decimal)billedUnitPrice, 2);
        var totalOvercharge = Math.Round((billedDecimal - agreement.AgreedUnitPrice) * quantity, 2);
        var supplierName = agreement.Supplier?.Name ?? "Supplier";
        var supplierEmail = agreement.Supplier?.Email ?? string.Empty;

        if (totalOvercharge <= 0)
        {
            return new { Success = false, Error = $"No overcharge detected: billed price ({billedDecimal:N2}) does not exceed agreed price ({agreement.AgreedUnitPrice:N2})." };
        }

        var payloadJson = JsonSerializer.Serialize(new
        {
            supplier = supplierName,
            to = supplierEmail,
            invoiceNumber = cleanInvoice,
            sku = agreement.Product?.Sku ?? cleanSku,
            billedUnitPrice = billedDecimal,
            agreedUnitPrice = agreement.AgreedUnitPrice,
            quantity,
            totalOvercharge,
            currency,
            requestedAction = $"Issue Credit Note for {cleanInvoice}"
        }, JsonOptions);

        var action = new PendingAgentAction
        {
            TenantId = tenantId,
            RequestedByUserId = "copilot-ap-audit-agent",
            ActionType = AgentActionType.SendDiscrepancyEmail,
            PayloadJson = payloadJson,
            ReasoningSummary = string.IsNullOrWhiteSpace(reasoningSummary)
                ? $"Invoice {cleanInvoice} billed {cleanSku} at {billedDecimal:N2} {currency} vs agreed {agreement.AgreedUnitPrice:N2} {currency}."
                : reasoningSummary.Trim(),
            Status = AgentActionStatus.Pending,
            CreatedAt = DateTime.UtcNow
        };

        await pendingActionRepository.AddAsync(action, ct);
        await unitOfWork.SaveChangesAsync(ct);

        recordToolTrace($"propose_discrepancy_email({cleanInvoice}, {cleanSku}, overcharge={totalOvercharge:N2} {currency}) -> Pending {action.Id}");

        return new
        {
            Success = true,
            ProposalId = action.Id,
            Status = action.Status.ToString(),
            ActionType = action.ActionType.ToString(),
            Supplier = supplierName,
            SupplierEmail = supplierEmail,
            InvoiceNumber = cleanInvoice,
            Sku = agreement.Product?.Sku ?? cleanSku,
            BilledUnitPrice = billedDecimal,
            AgreedUnitPrice = agreement.AgreedUnitPrice,
            Quantity = quantity,
            TotalOvercharge = totalOvercharge,
            Currency = currency,
            Message = $"Discrepancy email proposal {action.Id} for {cleanInvoice} queued as Pending for Manager Approval. Overcharge: {totalOvercharge:N2} {currency}."
        };
    }
}
