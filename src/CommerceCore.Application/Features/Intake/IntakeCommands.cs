using CommerceCore.Application.Common.Behaviors;
using CommerceCore.Application.Common.Exceptions;
using CommerceCore.Application.DTOs;
using CommerceCore.Application.Interfaces;
using CommerceCore.Application.Interfaces.AI;
using CommerceCore.Application.Services;
using CommerceCore.Domain.Entities;
using CommerceCore.Domain.Enums;
using FluentValidation;
using MediatR;

namespace CommerceCore.Application.Features.Intake;

// 1. Upload & Analyze Supplier Invoice (AI Extraction Stub + Real Deterministic Discrepancy Calculation)
public record AnalyzeSupplierInvoiceCommand(
    Guid TenantId,
    Guid? SupplierId,
    string FileName,
    Stream FileStream,
    string RequestedByUserId,
    string UserRole) : IRequest<InvoiceIntakeAnalysisResultDto>;

public sealed class AnalyzeSupplierInvoiceCommandValidator : AbstractValidator<AnalyzeSupplierInvoiceCommand>
{
    public AnalyzeSupplierInvoiceCommandValidator()
    {
        RuleFor(x => x.TenantId).NotEmpty();
        RuleFor(x => x.FileName).NotEmpty().MaximumLength(260);
    }
}

public sealed class AnalyzeSupplierInvoiceCommandHandler(
    IDocumentIntakeService documentIntakeService,
    ISupplierRepository supplierRepository,
    IProductRepository productRepository,
    ITenantRepository tenantRepository,
    IUnitOfWork unitOfWork)
    : IRequestHandler<AnalyzeSupplierInvoiceCommand, InvoiceIntakeAnalysisResultDto>
{
    public async Task<InvoiceIntakeAnalysisResultDto> Handle(AnalyzeSupplierInvoiceCommand request, CancellationToken ct)
    {
        var tenant = await tenantRepository.GetByIdAsync(request.TenantId, ct)
            ?? throw new DomainRuleException("Target tenant was not found.", 404);

        var suppliers = await supplierRepository.GetByTenantAsync(request.TenantId, ct);
        if (suppliers.Count == 0)
        {
            throw new DomainRuleException(
                $"Tenant '{tenant.Name}' has no registered B2B suppliers configured for invoice reconciliation. Switch to 'Delta Trading & Distribution' or add a supplier first.",
                400);
        }

        var extracted = await documentIntakeService.ExtractSupplierInvoiceAsync(
            request.FileStream,
            request.FileName,
            request.TenantId,
            ct);

        var selectedSupplier = request.SupplierId.HasValue
            ? suppliers.FirstOrDefault(s => s.Id == request.SupplierId.Value)
            : suppliers.FirstOrDefault(s => s.Name.Contains(extracted.DetectedSupplierName, StringComparison.OrdinalIgnoreCase))
              ?? suppliers[0];

        if (selectedSupplier is null)
        {
            throw new DomainRuleException("Selected supplier does not belong to the active tenant.", 400);
        }

        var normalizedInvoiceNumber = string.IsNullOrWhiteSpace(extracted.InvoiceNumber)
            ? "UNKNOWN"
            : extracted.InvoiceNumber.Trim().ToUpperInvariant();

        var isValidInvoiceNumber = !string.IsNullOrWhiteSpace(normalizedInvoiceNumber)
            && !string.Equals(normalizedInvoiceNumber, "UNKNOWN", StringComparison.OrdinalIgnoreCase);

        if (isValidInvoiceNumber)
        {
            var existingInvoice = await supplierRepository.GetInvoiceBySupplierAndNumberAsync(
                request.TenantId,
                selectedSupplier.Id,
                normalizedInvoiceNumber,
                ct);

            if (existingInvoice is not null)
            {
                throw new DuplicateSupplierInvoiceException(
                    existingInvoice.Id,
                    request.TenantId,
                    selectedSupplier.Id,
                    normalizedInvoiceNumber);
            }
        }

        var agreements = await supplierRepository.GetPriceAgreementsAsync(request.TenantId, selectedSupplier.Id, ct);
        var products = await productRepository.GetByTenantWithStocksAsync(request.TenantId, null, ct);

        var (evaluatedLines, totalBilled, totalAgreed, totalDiscrepancy) = InvoiceDiscrepancyCalculator.Evaluate(
            extracted.Items,
            agreements,
            products,
            DateTime.UtcNow);

        var invoiceStatus = totalDiscrepancy > 0m || evaluatedLines.Any(l => l.HasDiscrepancy)
            ? InvoiceStatus.DiscrepancyFound
            : InvoiceStatus.PendingReview;

        var invoice = new SupplierInvoice
        {
            TenantId = request.TenantId,
            SupplierId = selectedSupplier.Id,
            InvoiceNumber = normalizedInvoiceNumber,
            RawFilePath = $"uploads/invoices/{request.TenantId}/{Path.GetFileName(request.FileName)}",
            Status = invoiceStatus,
            TotalDiscrepancyAmount = totalDiscrepancy,
            CreatedAt = DateTime.UtcNow,
            Items = evaluatedLines.Select(l => new SupplierInvoiceItem
            {
                TenantId = request.TenantId,
                ProductId = l.ProductId,
                Sku = l.Sku,
                Description = l.Description,
                Quantity = l.Quantity,
                BilledUnitPrice = l.BilledUnitPrice,
                AgreedUnitPrice = l.AgreedUnitPrice,
                DiscrepancyAmount = l.LineDiscrepancyAmount
            }).ToList()
        };

        await supplierRepository.AddInvoiceAsync(invoice, ct);
        await unitOfWork.SaveChangesAsync(ct);

        return new InvoiceIntakeAnalysisResultDto(
            SavedInvoiceId: invoice.Id,
            IsStubAiExtraction: extracted.IsStubResult,
            PhaseBannerMessage: extracted.PhaseNotice,
            SupplierId: selectedSupplier.Id,
            SupplierName: selectedSupplier.Name,
            InvoiceNumber: invoice.InvoiceNumber,
            Currency: tenant.Currency,
            Status: invoice.Status.ToString(),
            TotalBilledAmount: totalBilled,
            TotalAgreedAmount: totalAgreed,
            TotalDiscrepancyAmount: totalDiscrepancy,
            Lines: evaluatedLines);
    }
}

// 2. Parse WhatsApp / Unstructured Order Message
public record ParseWhatsAppOrderCommand(
    Guid TenantId,
    string RawMessage,
    string UserRole) : IRequest<EnrichedOrderDraftResultDto>;

public sealed class ParseWhatsAppOrderCommandValidator : AbstractValidator<ParseWhatsAppOrderCommand>
{
    public ParseWhatsAppOrderCommandValidator()
    {
        RuleFor(x => x.TenantId).NotEmpty();
        RuleFor(x => x.RawMessage).NotEmpty().MinimumLength(3).MaximumLength(4000);
    }
}

public sealed class ParseWhatsAppOrderCommandHandler(
    IAiGuardrailService guardrailService,
    IDocumentIntakeService documentIntakeService,
    IProductCatalogVectorService productCatalogVectorService,
    IProductRepository productRepository,
    ITenantRepository tenantRepository)
    : IRequestHandler<ParseWhatsAppOrderCommand, EnrichedOrderDraftResultDto>
{
    private const float SemanticMatchThreshold = 0.60f;

    public async Task<EnrichedOrderDraftResultDto> Handle(ParseWhatsAppOrderCommand request, CancellationToken ct)
    {
        var guardrail = await guardrailService.ValidateInputAsync(request.RawMessage, request.UserRole, ct);
        if (!guardrail.IsAllowed)
        {
            throw new DomainRuleException(guardrail.BlockedReason ?? "Input blocked by AI Guardrails.", 400);
        }

        var tenant = await tenantRepository.GetByIdAsync(request.TenantId, ct)
            ?? throw new DomainRuleException("Target tenant was not found.", 404);

        var draft = await documentIntakeService.ParseOrderMessageAsync(request.RawMessage, request.TenantId, ct);
        var catalog = await productRepository.GetByTenantWithStocksAsync(request.TenantId, null, ct);

        var productsBySku = catalog.ToDictionary(
            p => p.Sku.Trim().ToUpperInvariant(),
            p => p);

        var productsById = catalog.ToDictionary(p => p.Id, p => p);

        var enrichedLines = new List<EnrichedOrderDraftLineDto>();
        decimal totalAmount = 0m;

        foreach (var item in draft.Items)
        {
            Product? matchedProduct = null;
            string matchStatus = "Unmatched";
            bool isSemanticMatch = false;

            // Hybrid Resolution Strategy:
            // Step 1 — Exact SQL SKU Match FIRST:
            // Why run deterministic SQL lookup before Semantic Vector Search?
            // 1. Zero Latency & Zero Token Cost: In-memory hash lookup takes nanoseconds vs an embedding call + gRPC search.
            // 2. 100% Precision on Part Numbers: Dense embeddings capture conceptual similarity and can confuse
            //    neighboring alphanumeric codes (e.g., "SKU-1042-PRO" vs "SKU-1048-PRO"), whereas exact SKU lookup never misses.
            if (!string.IsNullOrWhiteSpace(item.Sku) &&
                productsBySku.TryGetValue(item.Sku.Trim().ToUpperInvariant(), out var exactProduct))
            {
                matchedProduct = exactProduct;
                matchStatus = "Exact SKU Match";
            }
            // Step 2 — Semantic Qdrant Fallback (>= 0.60f):
            // Triggered ONLY when the customer wrote a colloquial description (e.g., "2 شاشة إل جي 27 بوصة") without a valid SKU.
            else if (!string.IsNullOrWhiteSpace(item.RequestedItemText))
            {
                var semanticMatch = await productCatalogVectorService.SearchBestMatchAsync(
                    request.TenantId,
                    item.RequestedItemText,
                    SemanticMatchThreshold,
                    ct);

                if (semanticMatch is not null &&
                    productsById.TryGetValue(semanticMatch.ProductId, out var vectorProduct))
                {
                    matchedProduct = vectorProduct;
                    isSemanticMatch = true;
                    var scorePercent = Math.Round(semanticMatch.Score * 100f, 0);
                    matchStatus = $"Semantic Match ({scorePercent:F0}%)";
                }
            }

            // Step 3 — Live SQL Pricing & Stock Calculation (Single Source of Truth):
            var unitPrice = matchedProduct?.UnitPrice ?? 0m;
            var lineTotal = decimal.Round(unitPrice * item.Quantity, 2, MidpointRounding.AwayFromZero);
            var availableStock = matchedProduct?.BranchStocks.Sum(s => s.QuantityOnHand) ?? 0;
            var isInStock = matchedProduct is not null && availableStock >= item.Quantity;
            totalAmount += lineTotal;

            var displayProductName = matchedProduct is null
                ? "Unmatched"
                : isSemanticMatch
                    ? $"{matchedProduct.Name} — {matchStatus}"
                    : matchedProduct.Name;

            var displaySku = matchedProduct?.Sku
                ?? (string.IsNullOrWhiteSpace(item.Sku) ? "UNMATCHED" : item.Sku);

            enrichedLines.Add(new EnrichedOrderDraftLineDto(
                Sku: displaySku,
                RequestedItemText: item.RequestedItemText,
                MatchedProductId: matchedProduct?.Id,
                MatchedProductName: displayProductName,
                Quantity: item.Quantity,
                UnitPrice: unitPrice,
                LineTotal: lineTotal,
                AvailableStock: availableStock,
                IsInStock: isInStock,
                MatchStatus: matchStatus));
        }

        return new EnrichedOrderDraftResultDto(
            IsStubAiParsing: draft.IsStubResult,
            PhaseBannerMessage: draft.PhaseNotice,
            CustomerName: draft.CustomerName,
            DetectedLanguage: draft.DetectedLanguage,
            Channel: draft.Channel.ToString(),
            EstimatedTotalAmount: totalAmount,
            Currency: tenant.Currency,
            Lines: enrichedLines);
    }
}
