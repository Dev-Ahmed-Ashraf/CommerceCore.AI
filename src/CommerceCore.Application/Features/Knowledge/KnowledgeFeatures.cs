using CommerceCore.Application.Common.Behaviors;
using CommerceCore.Application.DTOs;
using CommerceCore.Application.Interfaces;
using CommerceCore.Application.Interfaces.AI;
using CommerceCore.Domain.Entities;
using CommerceCore.Domain.Enums;
using FluentValidation;
using MediatR;

namespace CommerceCore.Application.Features.Knowledge;

public record GetKnowledgeDocumentsQuery(Guid TenantId) : IRequest<IReadOnlyList<KnowledgeDocumentDto>>;

public sealed class GetKnowledgeDocumentsQueryHandler(IKnowledgeDocumentRepository documentRepository)
    : IRequestHandler<GetKnowledgeDocumentsQuery, IReadOnlyList<KnowledgeDocumentDto>>
{
    public async Task<IReadOnlyList<KnowledgeDocumentDto>> Handle(GetKnowledgeDocumentsQuery request, CancellationToken ct)
    {
        var docs = await documentRepository.GetByTenantAsync(request.TenantId, ct);
        return docs.Select(d => new KnowledgeDocumentDto(
            d.Id,
            d.TenantId,
            d.BranchId,
            d.Branch?.Name,
            d.Title,
            d.FileName,
            d.DocumentType.ToString(),
            d.IsIndexed,
            d.UploadedAt))
            .ToList();
    }
}

public record UploadKnowledgeDocumentCommand(
    Guid TenantId,
    Guid? BranchId,
    string Title,
    string FileName,
    DocumentType DocumentType,
    Stream? FileStream = null,
    string? RawText = null) : IRequest<KnowledgeDocumentDto>;

public sealed class UploadKnowledgeDocumentCommandValidator : AbstractValidator<UploadKnowledgeDocumentCommand>
{
    public UploadKnowledgeDocumentCommandValidator()
    {
        RuleFor(x => x.TenantId).NotEmpty();
        RuleFor(x => x.Title).NotEmpty().MaximumLength(200);
        RuleFor(x => x.FileName).NotEmpty().MaximumLength(260);
        RuleFor(x => x)
            .Must(x => x.FileStream is not null || !string.IsNullOrWhiteSpace(x.RawText))
            .WithMessage("Attach a .pdf, .txt, or .md document (or provide RawText) to ingest.");
    }
}

public sealed class UploadKnowledgeDocumentCommandHandler(
    IKnowledgeDocumentRepository documentRepository,
    IKnowledgeIngestionService knowledgeIngestionService,
    IUnitOfWork unitOfWork)
    : IRequestHandler<UploadKnowledgeDocumentCommand, KnowledgeDocumentDto>
{
    public async Task<KnowledgeDocumentDto> Handle(UploadKnowledgeDocumentCommand request, CancellationToken ct)
    {
        var document = new KnowledgeDocument
        {
            TenantId = request.TenantId,
            BranchId = request.BranchId,
            Title = request.Title.Trim(),
            FileName = request.FileName.Trim(),
            DocumentType = request.DocumentType,
            IsIndexed = false,
            UploadedAt = DateTime.UtcNow
        };

        await documentRepository.AddAsync(document, ct);
        await unitOfWork.SaveChangesAsync(ct);

        var chunksIndexed = await knowledgeIngestionService.IngestDocumentAsync(
            new KnowledgeDocumentIngestionRequest(
                TenantId: document.TenantId,
                BranchId: document.BranchId,
                DocumentId: document.Id,
                Title: document.Title,
                FileName: document.FileName,
                DocumentType: document.DocumentType.ToString(),
                FileStream: request.FileStream,
                RawText: request.RawText),
            ct);

        document.IsIndexed = chunksIndexed > 0;
        await unitOfWork.SaveChangesAsync(ct);

        return new KnowledgeDocumentDto(
            document.Id,
            document.TenantId,
            document.BranchId,
            null,
            document.Title,
            document.FileName,
            document.DocumentType.ToString(),
            document.IsIndexed,
            document.UploadedAt);
    }
}

public record AskKnowledgeCopilotQuery(
    Guid TenantId,
    Guid? BranchId,
    string Query,
    string UserRole) : IRequest<KnowledgeSearchResponseDto>;

public sealed class AskKnowledgeCopilotQueryValidator : AbstractValidator<AskKnowledgeCopilotQuery>
{
    public AskKnowledgeCopilotQueryValidator()
    {
        RuleFor(x => x.TenantId).NotEmpty();
        RuleFor(x => x.Query).NotEmpty().MaximumLength(2000);
    }
}

public sealed class AskKnowledgeCopilotQueryHandler(
    IAiGuardrailService guardrailService,
    IKnowledgeSearchService knowledgeSearchService)
    : IRequestHandler<AskKnowledgeCopilotQuery, KnowledgeSearchResponseDto>
{
    public async Task<KnowledgeSearchResponseDto> Handle(AskKnowledgeCopilotQuery request, CancellationToken ct)
    {
        var guardrail = await guardrailService.ValidateInputAsync(request.Query, request.UserRole, ct);
        if (!guardrail.IsAllowed)
        {
            throw new DomainRuleException(guardrail.BlockedReason ?? "Query blocked by AI Guardrails.", 400);
        }

        return await knowledgeSearchService.SearchAsync(request.Query, request.TenantId, request.BranchId, ct);
    }
}
