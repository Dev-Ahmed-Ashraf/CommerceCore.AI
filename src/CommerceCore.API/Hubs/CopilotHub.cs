using System.Text;
using CommerceCore.Application.DTOs;
using CommerceCore.Application.Interfaces.AI;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.AI;

namespace CommerceCore.API.Hubs;

/// <summary>
/// SignalR Hub (/hubs/copilot) streaming grounded Qdrant RAG responses and verified citations in real time.
/// </summary>
[Authorize]
public sealed class CopilotHub(
    IChatClient chatClient,
    IKnowledgeSearchService knowledgeSearchService,
    ILogger<CopilotHub> logger) : Hub
{
    public async Task StreamCopilotQuery(string query, Guid? branchId)
    {
        var claimTenant = Context.User?.FindFirst("tenant_id")?.Value;
        if (!Guid.TryParse(claimTenant, out var tenantId) || tenantId == Guid.Empty)
        {
            throw new HubException("Authenticated token is missing a valid 'tenant_id' claim.");
        }

        var ct = Context.ConnectionAborted;

        logger.LogInformation(
            "[RAG Phase 2 Streaming] CopilotHub query from {ConnectionId} for Tenant {TenantId} (Branch={BranchId})",
            Context.ConnectionId,
            tenantId,
            branchId?.ToString() ?? "ALL");

        try
        {
            // 1. Retrieve multi-tenant Qdrant context & verified citations first
            var retrieval = await knowledgeSearchService.RetrieveContextAsync(query, tenantId, branchId, ct);

            // 2. Hallucination Short-Circuit: 0 chunks >= 0.55f -> reply immediately without calling Gemini
            if (!retrieval.HasMatches)
            {
                await Clients.Caller.SendAsync("CopilotToken", retrieval.ShortCircuitAnswer, ct);

                var noMatchResult = new KnowledgeSearchResponseDto(
                    IsStubResult: false,
                    PhaseNotice: retrieval.PhaseNotice,
                    SynthesizedAnswer: retrieval.ShortCircuitAnswer,
                    Citations: []);

                await Clients.Caller.SendAsync("CopilotComplete", noMatchResult, ct);
                return;
            }

            // 3. Stream grounded RAG answer token-by-token with Temperature = 0.1f and FinOps audit metadata
            var messages = new List<ChatMessage>
            {
                new(ChatRole.System, retrieval.SystemPrompt),
                new(ChatRole.User, retrieval.UserPromptWithContext)
            };

            var options = new ChatOptions
            {
                Temperature = 0.1f,
                AdditionalProperties = new AdditionalPropertiesDictionary
                {
                    ["TenantId"] = tenantId,
                    ["FeatureName"] = "RagCopilotStreaming"
                }
            };

            var fullAnswer = new StringBuilder();

            await foreach (var update in chatClient.GetStreamingResponseAsync(messages, options, ct))
            {
                if (!string.IsNullOrEmpty(update.Text))
                {
                    fullAnswer.Append(update.Text);
                    await Clients.Caller.SendAsync("CopilotToken", update.Text, ct);
                }
            }

            var finalResult = new KnowledgeSearchResponseDto(
                IsStubResult: false,
                PhaseNotice: retrieval.PhaseNotice,
                SynthesizedAnswer: fullAnswer.ToString(),
                Citations: retrieval.Citations);

            await Clients.Caller.SendAsync("CopilotComplete", finalResult, ct);
        }
        catch (OperationCanceledException)
        {
            logger.LogWarning("SignalR RAG streaming cancelled by client {ConnectionId}.", Context.ConnectionId);
        }
    }
}
