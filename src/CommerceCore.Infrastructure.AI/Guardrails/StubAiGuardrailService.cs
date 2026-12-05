using CommerceCore.Application.DTOs;
using CommerceCore.Application.Interfaces.AI;
using Microsoft.Extensions.Logging;

namespace CommerceCore.Infrastructure.AI.Guardrails;

public sealed class StubAiGuardrailService(ILogger<StubAiGuardrailService> logger) : IAiGuardrailService
{
    public Task<GuardrailValidationResultDto> ValidateInputAsync(
        string input,
        string userRole,
        CancellationToken cancellationToken = default)
    {
        // TODO: Phase 4 - Implement Prompt Injection & RBAC checks
        logger.LogInformation(
            "[STUB Phase 4] ValidateInputAsync invoked for role '{UserRole}' ({Length} chars).",
            userRole,
            input?.Length ?? 0);

        return Task.FromResult(new GuardrailValidationResultDto(
            IsAllowed: true,
            IsStubResult: true,
            BlockedReason: null,
            PhaseNotice: "AI Phase 4 Pending — Prompt injection classifier, PII redaction & policy guardrails are currently stubbed (pass-through)."));
    }
}
