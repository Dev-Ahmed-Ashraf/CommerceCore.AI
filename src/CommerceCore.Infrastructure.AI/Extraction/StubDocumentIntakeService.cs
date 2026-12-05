using CommerceCore.Application.DTOs;
using CommerceCore.Application.Interfaces.AI;
using CommerceCore.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace CommerceCore.Infrastructure.AI.Extraction;

public sealed class StubDocumentIntakeService(ILogger<StubDocumentIntakeService> logger) : IDocumentIntakeService
{
    private static readonly Guid CairoTechTenantId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    public Task<ExtractedSupplierInvoiceDto> ExtractSupplierInvoiceAsync(
        Stream fileStream,
        string fileName,
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        // TODO: Phase 1 - Implement Structured Output + Vision extraction
        logger.LogInformation(
            "[STUB Phase 1] ExtractSupplierInvoiceAsync invoked for file '{FileName}' on Tenant '{TenantId}'. Returning placeholder extraction payload.",
            fileName,
            tenantId);

        if (tenantId == CairoTechTenantId)
        {
            var ecomStub = new ExtractedSupplierInvoiceDto(
                IsStubResult: true,
                PhaseNotice: "AI Phase 1 Pending — Vision OCR & Structured JSON Schema extraction is currently stubbed. Deterministic C# price discrepancy verification below is live.",
                DetectedSupplierName: "MENA Tech Authorized Distributors",
                InvoiceNumber: $"STUB-CT-{DateTime.UtcNow:MMdd-HHmm}",
                InvoiceDate: DateTime.UtcNow.Date,
                Currency: "EGP",
                Items:
                [
                    new ExtractedInvoiceLineDto("CT-GPU-4070", "MSI GeForce RTX 4070 SUPER 12GB Gaming X", 4, 33200.00m),
                    new ExtractedInvoiceLineDto("CT-SSD-2TB", "Samsung 990 PRO 2TB PCIe 4.0 NVMe SSD", 10, 7900.00m),
                    new ExtractedInvoiceLineDto("CT-AUD-XM5", "Sony WH-1000XM5 Wireless ANC Headphones", 6, 15450.00m)
                ]);

            return Task.FromResult(ecomStub);
        }

        var b2bStub = new ExtractedSupplierInvoiceDto(
            IsStubResult: true,
            PhaseNotice: "AI Phase 1 Pending — Vision OCR & Structured JSON Schema extraction is currently stubbed. Deterministic C# price discrepancy verification below is live.",
            DetectedSupplierName: "Nile Industrial Supplies Co.",
            InvoiceNumber: $"STUB-INV-{DateTime.UtcNow:MMdd-HHmm}",
            InvoiceDate: DateTime.UtcNow.Date,
            Currency: "EGP",
            Items:
            [
                new ExtractedInvoiceLineDto("SKU-1001-PRO", "Industrial Hydraulic Valve 2-Inch", 15, 2180.00m),
                new ExtractedInvoiceLineDto("SKU-1011-PRO", "SKF Deep Groove Bearing 6208-2RS", 40, 370.00m),
                new ExtractedInvoiceLineDto("SKU-1015-PRO", "Pneumatic Air Cylinder 50x200mm", 8, 2790.00m)
            ]);

        return Task.FromResult(b2bStub);
    }

    public Task<ParsedOrderDraftDto> ParseOrderMessageAsync(
        string rawMessage,
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        // TODO: Phase 1 - Implement Arabic/English WhatsApp order parsing
        logger.LogInformation(
            "[STUB Phase 1] ParseOrderMessageAsync invoked on Tenant '{TenantId}' ({Length} chars).",
            tenantId,
            rawMessage.Length);

        var containsArabic = rawMessage.Any(ch => ch >= 0x0600 && ch <= 0x06FF);
        var detectedLang = containsArabic ? "Arabic / Franco-Arab (Stubbed)" : "English (Stubbed)";

        if (tenantId == CairoTechTenantId)
        {
            return Task.FromResult(new ParsedOrderDraftDto(
                IsStubResult: true,
                PhaseNotice: "AI Phase 1 Pending — Multilingual WhatsApp / Unstructured order parser is currently stubbed. Catalog & stock enrichment below is live.",
                CustomerName: "Mostafa El-masry (WhatsApp Stub)",
                DetectedLanguage: detectedLang,
                Channel: OrderChannel.WhatsApp,
                Items:
                [
                    new ParsedOrderLineDraftDto("CT-MON-27Q", "2x LG 27 inch QHD Monitor", 2),
                    new ParsedOrderLineDraftDto("CT-SSD-2TB", "1x Samsung 990 Pro 2TB SSD", 1)
                ]));
        }

        return Task.FromResult(new ParsedOrderDraftDto(
            IsStubResult: true,
            PhaseNotice: "AI Phase 1 Pending — Multilingual WhatsApp / Unstructured order parser is currently stubbed. Catalog & stock enrichment below is live.",
            CustomerName: "El-Nasr Engineering Works (WhatsApp Stub)",
            DetectedLanguage: detectedLang,
            Channel: OrderChannel.WhatsApp,
            Items:
            [
                new ParsedOrderLineDraftDto("SKU-1001-PRO", "12x Hydraulic Valve 2-Inch", 12),
                new ParsedOrderLineDraftDto("SKU-1008-PRO", "20x Stretch Pallet Wrap Boxes", 20),
                new ParsedOrderLineDraftDto("SKU-1042-PRO", "5x Siemens S7-1200 Expansion Module", 5)
            ]));
    }
}
