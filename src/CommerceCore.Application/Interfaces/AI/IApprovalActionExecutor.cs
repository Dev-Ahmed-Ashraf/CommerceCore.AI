using CommerceCore.Domain.Entities;

namespace CommerceCore.Application.Interfaces.AI;

public record ApprovalExecutionResult(string ReferenceNumber, string Summary);

/// <summary>
/// Dispatches approved HITL agent proposals into ERP side-effects and FinOps audit records.
/// Separating approval workflow state transitions from execution side-effects keeps
/// ReviewPendingAgentActionCommandHandler focused on RBAC, tenant isolation, and idempotency.
/// </summary>
public interface IApprovalActionExecutor
{
    Task<ApprovalExecutionResult> ExecuteApprovedActionAsync(
        PendingAgentAction action,
        string reviewedByUserId,
        CancellationToken ct = default);
}

public interface ISupplierNotificationService
{
    Task<string> SendDiscrepancyNoticeAsync(
        Guid tenantId,
        string supplierEmail,
        string invoiceNumber,
        string sku,
        decimal totalOvercharge,
        CancellationToken ct = default);
}
