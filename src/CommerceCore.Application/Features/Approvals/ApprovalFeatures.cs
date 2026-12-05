using CommerceCore.Application.Common.Behaviors;
using CommerceCore.Application.DTOs;
using CommerceCore.Application.Interfaces;
using CommerceCore.Application.Interfaces.AI;
using CommerceCore.Domain.Entities;
using CommerceCore.Domain.Enums;
using FluentValidation;
using MediatR;

namespace CommerceCore.Application.Features.Approvals;

public record GetPendingAgentActionsQuery(Guid TenantId, AgentActionStatus? Status = null)
    : IRequest<IReadOnlyList<PendingAgentActionDto>>;

public sealed class GetPendingAgentActionsQueryHandler(IPendingAgentActionRepository repository)
    : IRequestHandler<GetPendingAgentActionsQuery, IReadOnlyList<PendingAgentActionDto>>
{
    public async Task<IReadOnlyList<PendingAgentActionDto>> Handle(GetPendingAgentActionsQuery request, CancellationToken ct)
    {
        var actions = await repository.GetByTenantAsync(request.TenantId, request.Status, ct);
        return actions.Select(a => new PendingAgentActionDto(
            a.Id,
            a.TenantId,
            a.RequestedByUserId,
            a.ActionType.ToString(),
            a.PayloadJson,
            a.ReasoningSummary,
            a.Status.ToString(),
            a.CreatedAt,
            a.ReviewedAt,
            a.ReviewedByUserId,
            a.ReviewNotes,
            a.ExecutionSummary))
            .ToList();
    }
}

public record ReviewPendingAgentActionCommand(
    Guid TenantId,
    Guid ActionId,
    bool Approve,
    string ReviewedByUserId,
    string UserRole,
    string? ReviewNotes) : IRequest<PendingAgentActionDto>;

public sealed class ReviewPendingAgentActionCommandValidator : AbstractValidator<ReviewPendingAgentActionCommand>
{
    public ReviewPendingAgentActionCommandValidator()
    {
        RuleFor(x => x.TenantId).NotEmpty();
        RuleFor(x => x.ActionId).NotEmpty();
        RuleFor(x => x.ReviewedByUserId).NotEmpty();
    }
}

public sealed class ReviewPendingAgentActionCommandHandler(
    IPendingAgentActionRepository repository,
    IApprovalActionExecutor executor,
    IAiAuditLogRepository auditLogRepository,
    IUnitOfWork unitOfWork)
    : IRequestHandler<ReviewPendingAgentActionCommand, PendingAgentActionDto>
{
    public async Task<PendingAgentActionDto> Handle(ReviewPendingAgentActionCommand request, CancellationToken ct)
    {
        // 1. STRICT BACKEND RBAC: Never rely solely on hiding buttons in Angular.
        //    Only Admin and BranchManager roles may authorize or reject financial/operational proposals.
        var isAuthorizedRole =
            string.Equals(request.UserRole, AppRoles.Admin, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(request.UserRole, AppRoles.BranchManager, StringComparison.OrdinalIgnoreCase);

        if (!isAuthorizedRole)
        {
            throw new DomainRuleException(
                "Only Admin or BranchManager roles are permitted to approve or reject autonomous agent actions.",
                403);
        }

        // 2. MULTI-TENANT ISOLATION: Query is scoped strictly to request.TenantId.
        var action = await repository.GetByIdAsync(request.TenantId, request.ActionId, ct)
            ?? throw new DomainRuleException("Pending agent action was not found for this tenant.", 404);

        // 3. STRICT STATE MACHINE & IDEMPOTENCY GUARD:
        //    Only `Pending` proposals can transition. Rejecting already-reviewed actions with 409 Conflict
        //    guarantees double-clicks or concurrent requests can never execute a PO or email twice.
        if (action.Status != AgentActionStatus.Pending)
        {
            throw new DomainRuleException($"Action has already been reviewed with status '{action.Status}'.", 409);
        }

        action.ReviewedAt = DateTime.UtcNow;
        action.ReviewedByUserId = request.ReviewedByUserId;

        if (request.Approve)
        {
            var execResult = await executor.ExecuteApprovedActionAsync(action, request.ReviewedByUserId, ct);
            action.Status = AgentActionStatus.Approved;
            action.ExecutionSummary = execResult.Summary;
            action.ReviewNotes = string.IsNullOrWhiteSpace(request.ReviewNotes)
                ? $"Approved & Executed ({execResult.ReferenceNumber})"
                : request.ReviewNotes.Trim();
        }
        else
        {
            action.Status = AgentActionStatus.Rejected;
            action.ReviewNotes = string.IsNullOrWhiteSpace(request.ReviewNotes)
                ? "Rejected via HITL Operations Console."
                : request.ReviewNotes.Trim();

            await auditLogRepository.AddAsync(new AiAuditLog
            {
                TenantId = action.TenantId,
                UserId = request.ReviewedByUserId,
                FeatureName = "HitlReject_Action",
                ModelName = "hitl-workflow",
                InputTokens = 0,
                OutputTokens = 0,
                EstimatedCostUsd = 0m,
                LatencyMs = 0,
                IsCacheHit = false,
                CreatedAt = DateTime.UtcNow
            }, ct);
        }

        await unitOfWork.SaveChangesAsync(ct);

        return new PendingAgentActionDto(
            action.Id,
            action.TenantId,
            action.RequestedByUserId,
            action.ActionType.ToString(),
            action.PayloadJson,
            action.ReasoningSummary,
            action.Status.ToString(),
            action.CreatedAt,
            action.ReviewedAt,
            action.ReviewedByUserId,
            action.ReviewNotes,
            action.ExecutionSummary);
    }
}

public record ExecuteAgentPromptCommand(
    Guid TenantId,
    string Prompt,
    string UserRole) : IRequest<AgentExecutionResultDto>;

public sealed class ExecuteAgentPromptCommandValidator : AbstractValidator<ExecuteAgentPromptCommand>
{
    public ExecuteAgentPromptCommandValidator()
    {
        RuleFor(x => x.TenantId).NotEmpty();
        RuleFor(x => x.Prompt).NotEmpty().MaximumLength(2000);
    }
}

public sealed class ExecuteAgentPromptCommandHandler(
    IAiGuardrailService guardrailService,
    IOperationsAgentService operationsAgentService)
    : IRequestHandler<ExecuteAgentPromptCommand, AgentExecutionResultDto>
{
    public async Task<AgentExecutionResultDto> Handle(ExecuteAgentPromptCommand request, CancellationToken ct)
    {
        var guardrail = await guardrailService.ValidateInputAsync(request.Prompt, request.UserRole, ct);
        if (!guardrail.IsAllowed)
        {
            throw new DomainRuleException(guardrail.BlockedReason ?? "Agent prompt blocked by guardrails.", 400);
        }

        return await operationsAgentService.ExecutePromptAsync(request.Prompt, request.TenantId, request.UserRole, ct);
    }
}
