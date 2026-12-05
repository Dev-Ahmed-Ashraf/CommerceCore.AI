using CommerceCore.Application.DTOs;
using CommerceCore.Application.Interfaces.AI;
using Microsoft.Extensions.Logging;

namespace CommerceCore.Infrastructure.AI.Rag;

public sealed class StubKnowledgeSearchService(ILogger<StubKnowledgeSearchService> logger) : IKnowledgeSearchService
{
    public Task<DocumentIndexingResultDto> IndexDocumentAsync(
        Guid documentId,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation(
            "[STUB Phase 2] IndexDocumentAsync invoked for DocumentId '{DocumentId}'.",
            documentId);

        return Task.FromResult(new DocumentIndexingResultDto(
            DocumentId: documentId,
            IsStubResult: true,
            IsIndexed: false,
            ChunksCreated: 0,
            Message: "Stub indexing placeholder."));
    }

    public Task<KnowledgeSearchResponseDto> SearchAsync(
        string query,
        Guid tenantId,
        Guid? branchId,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation(
            "[STUB Phase 2] SearchAsync invoked for Tenant '{TenantId}', Branch '{BranchId}'.",
            tenantId,
            branchId);

        return Task.FromResult(new KnowledgeSearchResponseDto(
            IsStubResult: true,
            PhaseNotice: "Stub knowledge search response.",
            SynthesizedAnswer: $"[Stubbed Copilot Response] {query}",
            Citations: []));
    }

    public Task<KnowledgeRetrievalContextDto> RetrieveContextAsync(
        string query,
        Guid tenantId,
        Guid? branchId,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new KnowledgeRetrievalContextDto(
            HasMatches: false,
            SystemPrompt: string.Empty,
            UserPromptWithContext: query,
            ShortCircuitAnswer: "[Stubbed Copilot Retrieval]",
            PhaseNotice: "Stub retrieval context.",
            Citations: []));
    }
}
