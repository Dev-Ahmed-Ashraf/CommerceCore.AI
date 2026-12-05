using CommerceCore.Application.DTOs;
using CommerceCore.Application.Features.AiOps;
using CommerceCore.Application.Features.Approvals;
using CommerceCore.Application.Features.BusinessExplorer;
using CommerceCore.Application.Features.Intake;
using CommerceCore.Application.Features.Knowledge;
using CommerceCore.Application.Interfaces;
using CommerceCore.Domain.Enums;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommerceCore.API.Controllers;

[Authorize]
[ApiController]
[Route("api/explorer")]
public sealed class ExplorerController(IMediator mediator, ITenantContext tenantContext) : ControllerBase
{
    [HttpGet("products")]
    public async Task<ActionResult<IReadOnlyList<ProductStockSummaryDto>>> GetProducts(
        [FromQuery] string? search = null,
        [FromQuery] bool lowStockOnly = false,
        CancellationToken ct = default)
    {
        var result = await mediator.Send(
            new GetProductsAndStocksQuery(tenantContext.TenantId, search, lowStockOnly), ct);
        return Ok(result);
    }

    [HttpGet("suppliers")]
    public async Task<ActionResult<SuppliersExplorerDto>> GetSuppliers(CancellationToken ct = default)
    {
        var result = await mediator.Send(new GetSuppliersExplorerQuery(tenantContext.TenantId), ct);
        return Ok(result);
    }

    [HttpGet("orders")]
    public async Task<ActionResult<IReadOnlyList<OrderDto>>> GetOrders(CancellationToken ct = default)
    {
        var result = await mediator.Send(new GetOrdersQuery(tenantContext.TenantId), ct);
        return Ok(result);
    }
}

[Authorize]
[ApiController]
[Route("api/intake")]
public sealed class IntakeController(IMediator mediator, ITenantContext tenantContext) : ControllerBase
{
    public sealed class InvoiceUploadForm
    {
        public IFormFile? File { get; set; }
        public Guid? SupplierId { get; set; }
    }

    public sealed record WhatsAppIntakeRequest(string RawMessage);

    [HttpPost("invoice")]
    [RequestSizeLimit(15 * 1024 * 1024)]
    public async Task<ActionResult<InvoiceIntakeAnalysisResultDto>> AnalyzeInvoice(
        [FromForm] InvoiceUploadForm form,
        CancellationToken ct)
    {
        await using var stream = form.File is not null
            ? form.File.OpenReadStream()
            : new MemoryStream();

        var fileName = form.File?.FileName ?? "sample-supplier-invoice.pdf";

        var result = await mediator.Send(new AnalyzeSupplierInvoiceCommand(
            tenantContext.TenantId,
            form.SupplierId,
            fileName,
            stream,
            tenantContext.UserId,
            tenantContext.UserRole), ct);

        return Ok(result);
    }

    [HttpPost("whatsapp-order")]
    public async Task<ActionResult<EnrichedOrderDraftResultDto>> ParseWhatsAppOrder(
        [FromBody] WhatsAppIntakeRequest request,
        CancellationToken ct)
    {
        var result = await mediator.Send(new ParseWhatsAppOrderCommand(
            tenantContext.TenantId,
            request.RawMessage,
            tenantContext.UserRole), ct);

        return Ok(result);
    }
}

[Authorize]
[ApiController]
[Route("api/knowledge")]
public sealed class KnowledgeController(IMediator mediator, ITenantContext tenantContext) : ControllerBase
{
    public sealed class UploadKnowledgeForm
    {
        public string Title { get; set; } = string.Empty;
        public string DocumentType { get; set; } = "Policy";
        public Guid? BranchId { get; set; }
        public IFormFile? File { get; set; }
        public string? RawText { get; set; }
    }

    public sealed record AskCopilotRequest(string Query, Guid? BranchId);

    [HttpGet("documents")]
    public async Task<ActionResult<IReadOnlyList<KnowledgeDocumentDto>>> GetDocuments(CancellationToken ct)
    {
        var docs = await mediator.Send(new GetKnowledgeDocumentsQuery(tenantContext.TenantId), ct);
        return Ok(docs);
    }

    [HttpPost("documents")]
    [RequestSizeLimit(25 * 1024 * 1024)]
    [Authorize(Roles = $"{AppRoles.Admin},{AppRoles.BranchManager}")]
    public async Task<ActionResult<KnowledgeDocumentDto>> UploadDocument(
        [FromForm] UploadKnowledgeForm form,
        CancellationToken ct)
    {
        if (!Enum.TryParse<DocumentType>(form.DocumentType, true, out var parsedType))
        {
            parsedType = DocumentType.Policy;
        }

        var fileName = form.File?.FileName ?? $"{form.Title.Trim().ToLowerInvariant().Replace(' ', '-')}.txt";
        await using var fileStream = form.File?.OpenReadStream();

        var created = await mediator.Send(new UploadKnowledgeDocumentCommand(
            tenantContext.TenantId,
            form.BranchId,
            form.Title,
            fileName,
            parsedType,
            fileStream,
            form.RawText), ct);

        return Ok(created);
    }

    [HttpPost("ask")]
    public async Task<ActionResult<KnowledgeSearchResponseDto>> AskCopilot(
        [FromBody] AskCopilotRequest request,
        CancellationToken ct)
    {
        var response = await mediator.Send(new AskKnowledgeCopilotQuery(
            tenantContext.TenantId,
            request.BranchId,
            request.Query,
            tenantContext.UserRole), ct);

        return Ok(response);
    }
}

[Authorize]
[ApiController]
[Route("api/approvals")]
public sealed class ApprovalsController(IMediator mediator, ITenantContext tenantContext) : ControllerBase
{
    public sealed record ReviewActionRequest(bool Approve, string? ReviewNotes);
    public sealed record AgentPromptRequest(string Prompt);

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<PendingAgentActionDto>>> GetActions(
        [FromQuery] string? status = null,
        CancellationToken ct = default)
    {
        AgentActionStatus? parsedStatus = Enum.TryParse<AgentActionStatus>(status, true, out var s) ? s : null;
        var actions = await mediator.Send(new GetPendingAgentActionsQuery(tenantContext.TenantId, parsedStatus), ct);
        return Ok(actions);
    }

    [HttpPost("{id:guid}/review")]
    public async Task<ActionResult<PendingAgentActionDto>> ReviewAction(
        Guid id,
        [FromBody] ReviewActionRequest request,
        CancellationToken ct)
    {
        var updated = await mediator.Send(new ReviewPendingAgentActionCommand(
            tenantContext.TenantId,
            id,
            request.Approve,
            tenantContext.UserId,
            tenantContext.UserRole,
            request.ReviewNotes), ct);

        return Ok(updated);
    }

    [HttpPost("agent-prompt")]
    public async Task<ActionResult<AgentExecutionResultDto>> ExecutePrompt(
        [FromBody] AgentPromptRequest request,
        CancellationToken ct)
    {
        var response = await mediator.Send(new ExecuteAgentPromptCommand(
            tenantContext.TenantId,
            request.Prompt,
            tenantContext.UserRole), ct);

        return Ok(response);
    }
}

[Authorize]
[ApiController]
[Route("api/ai-ops")]
public sealed class AiOpsController(IMediator mediator, ITenantContext tenantContext) : ControllerBase
{
    [HttpGet("dashboard")]
    public async Task<ActionResult<AiOpsDashboardDto>> GetDashboard(CancellationToken ct)
    {
        var dashboard = await mediator.Send(new GetAiOpsDashboardQuery(tenantContext.TenantId), ct);
        return Ok(dashboard);
    }
}
