using CommerceCore.Application.DTOs;
using CommerceCore.Application.Interfaces.AI;
using Microsoft.Extensions.Logging;

namespace CommerceCore.Infrastructure.AI.Agents;

public sealed class StubOperationsAgentService(ILogger<StubOperationsAgentService> logger) : IOperationsAgentService
{
    public Task<AgentExecutionResultDto> ExecutePromptAsync(
        string prompt,
        Guid tenantId,
        string userRole,
        CancellationToken cancellationToken = default)
    {
        // TODO: Phase 3 - Implement Semantic Kernel Agent + MCP Tools + HITL
        logger.LogInformation(
            "[STUB Phase 3] ExecutePromptAsync invoked for Tenant '{TenantId}' as Role '{UserRole}': {Prompt}",
            tenantId,
            userRole,
            prompt);

        return Task.FromResult(new AgentExecutionResultDto(
            IsStubResult: true,
            PhaseNotice: "AI Phase 3 Pending — Semantic Kernel Agent loop & MCP Tool execution are currently stubbed.",
            AgentResponse:
                $"[Stubbed Operations Agent] Acknowledged prompt as '{userRole}': \"{prompt}\". " +
                "Once Phase 3 is implemented, the agent will plan tool calls via MCP (stock lookup, supplier agreement verification) " +
                "and enqueue high-impact write operations into PendingAgentActions for Human-in-the-Loop approval.",
            CreatedPendingActionId: null,
            InvokedToolsPlaceholder: ["mcp.inventory.check_low_stock (stub)", "mcp.hitl.propose_action (stub)"]));
    }
}
