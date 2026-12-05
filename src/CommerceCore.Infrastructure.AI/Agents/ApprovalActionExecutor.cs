using System.Text.Json;
using CommerceCore.Application.Interfaces;
using CommerceCore.Application.Interfaces.AI;
using CommerceCore.Domain.Entities;
using CommerceCore.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace CommerceCore.Infrastructure.AI.Agents;

/// <summary>
/// Dispatches approved Human-in-the-Loop (HITL) proposals into real ERP state updates,
/// supplier notifications, and AI Ops audit trail entries.
///
/// WHY SEPARATE `IApprovalActionExecutor` FROM THE APPROVAL COMMAND HANDLER:
/// `ReviewPendingAgentActionCommandHandler` is responsible for security (RBAC, multi-tenant isolation)
/// and idempotent state transitions (`Pending` -> `Approved`/`Rejected`). Isolating side-effects in
/// `IApprovalActionExecutor` ensures ERP actions (PO issuance, invoice holds, notifications) only
/// execute after the state machine validates a legal transition, and makes each action type easy
/// to extend or swap with external ERP/SMTP integrations later.
/// </summary>
public sealed class ApprovalActionExecutor(
    ISupplierRepository supplierRepository,
    ISupplierNotificationService notificationService,
    IAiAuditLogRepository auditLogRepository,
    ILogger<ApprovalActionExecutor> logger) : IApprovalActionExecutor
{
    public async Task<ApprovalExecutionResult> ExecuteApprovedActionAsync(
        PendingAgentAction action,
        string reviewedByUserId,
        CancellationToken ct = default)
    {
        return action.ActionType switch
        {
            AgentActionType.CreatePurchaseOrder => await ExecutePurchaseOrderAsync(action, reviewedByUserId, ct),
            AgentActionType.SendDiscrepancyEmail => await ExecuteDiscrepancyEmailAsync(action, reviewedByUserId, ct),
            _ => await ExecuteGenericActionAsync(action, reviewedByUserId, ct)
        };
    }

    private async Task<ApprovalExecutionResult> ExecutePurchaseOrderAsync(
        PendingAgentAction action,
        string reviewedByUserId,
        CancellationToken ct)
    {
        var shortId = action.Id.ToString("N")[..4].ToUpperInvariant();
        var poNumber = $"PO-{DateTime.UtcNow:yyyyMMdd}-{shortId}";

        var supplier = "Contract Supplier";
        var branch = "Main Branch";
        var totalText = string.Empty;

        try
        {
            using var doc = JsonDocument.Parse(action.PayloadJson);
            var root = doc.RootElement;
            if (root.TryGetProperty("supplier", out var supProp))
                supplier = supProp.GetString() ?? supplier;
            if (root.TryGetProperty("branch", out var brProp))
                branch = brProp.GetString() ?? branch;

            var currency = root.TryGetProperty("currency", out var curProp) ? curProp.GetString() ?? "EGP" : "EGP";
            if (root.TryGetProperty("estimatedTotal", out var totalProp) && totalProp.TryGetDecimal(out var dec))
                totalText = $" | {dec:N2} {currency}";
            else if (root.TryGetProperty("estimatedTotalEgp", out var egpProp) && egpProp.TryGetDecimal(out var decEgp))
                totalText = $" | {decEgp:N2} EGP";
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "[HITL Execute PO] Could not parse PayloadJson for Action {ActionId}.", action.Id);
        }

        var summary = $"{poNumber} | {supplier} ({branch}){totalText}";

        await auditLogRepository.AddAsync(new AiAuditLog
        {
            TenantId = action.TenantId,
            UserId = reviewedByUserId,
            FeatureName = "HitlExecute_CreatePurchaseOrder",
            ModelName = "hitl-executor",
            InputTokens = 0,
            OutputTokens = 0,
            EstimatedCostUsd = 0m,
            LatencyMs = 0,
            IsCacheHit = false,
            CreatedAt = DateTime.UtcNow
        }, ct);

        logger.LogInformation("[HITL Execute PO] Action {ActionId} executed as {Summary}", action.Id, summary);
        return new ApprovalExecutionResult(poNumber, summary);
    }

    private async Task<ApprovalExecutionResult> ExecuteDiscrepancyEmailAsync(
        PendingAgentAction action,
        string reviewedByUserId,
        CancellationToken ct)
    {
        var supplierEmail = string.Empty;
        var invoiceNumber = string.Empty;
        var sku = string.Empty;
        var overcharge = 0m;

        try
        {
            using var doc = JsonDocument.Parse(action.PayloadJson);
            var root = doc.RootElement;

            if (root.TryGetProperty("to", out var toProp))
                supplierEmail = toProp.GetString() ?? string.Empty;
            if (root.TryGetProperty("invoiceNumber", out var invProp))
                invoiceNumber = invProp.GetString() ?? string.Empty;
            if (root.TryGetProperty("sku", out var skuProp))
                sku = skuProp.GetString() ?? string.Empty;

            if (root.TryGetProperty("totalOvercharge", out var ovProp) && ovProp.TryGetDecimal(out var dec))
                overcharge = dec;
            else if (root.TryGetProperty("totalOverchargeEgp", out var egpProp) && egpProp.TryGetDecimal(out var decEgp))
                overcharge = decEgp;
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "[HITL Execute Email] Could not parse PayloadJson for Action {ActionId}.", action.Id);
        }

        var invoiceStatusNote = string.Empty;
        if (!string.IsNullOrWhiteSpace(invoiceNumber))
        {
            var invoice = await supplierRepository.GetInvoiceByNumberAsync(action.TenantId, invoiceNumber, ct);
            if (invoice is not null)
            {
                invoice.Status = InvoiceStatus.DiscrepancyHold;
                invoiceStatusNote = $" | Invoice {invoice.InvoiceNumber} -> DiscrepancyHold";
            }
        }

        var receiptId = await notificationService.SendDiscrepancyNoticeAsync(
            action.TenantId,
            supplierEmail,
            invoiceNumber,
            sku,
            overcharge,
            ct);

        var summary = $"{receiptId}{invoiceStatusNote} | Dispatched to {(string.IsNullOrWhiteSpace(supplierEmail) ? "supplier" : supplierEmail)}";

        await auditLogRepository.AddAsync(new AiAuditLog
        {
            TenantId = action.TenantId,
            UserId = reviewedByUserId,
            FeatureName = "HitlExecute_SendDiscrepancyEmail",
            ModelName = "hitl-executor",
            InputTokens = 0,
            OutputTokens = 0,
            EstimatedCostUsd = 0m,
            LatencyMs = 0,
            IsCacheHit = false,
            CreatedAt = DateTime.UtcNow
        }, ct);

        return new ApprovalExecutionResult(receiptId, summary);
    }

    private async Task<ApprovalExecutionResult> ExecuteGenericActionAsync(
        PendingAgentAction action,
        string reviewedByUserId,
        CancellationToken ct)
    {
        var prefix = action.ActionType == AgentActionType.ApproveReturn ? "RMA" : "SO";
        var reference = $"{prefix}-{DateTime.UtcNow:yyyyMMdd}-{action.Id.ToString("N")[..4].ToUpperInvariant()}";
        var summary = $"{reference} | {action.ActionType} executed";

        await auditLogRepository.AddAsync(new AiAuditLog
        {
            TenantId = action.TenantId,
            UserId = reviewedByUserId,
            FeatureName = $"HitlExecute_{action.ActionType}",
            ModelName = "hitl-executor",
            InputTokens = 0,
            OutputTokens = 0,
            EstimatedCostUsd = 0m,
            LatencyMs = 0,
            IsCacheHit = false,
            CreatedAt = DateTime.UtcNow
        }, ct);

        return new ApprovalExecutionResult(reference, summary);
    }
}
