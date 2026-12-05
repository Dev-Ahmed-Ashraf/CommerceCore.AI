using CommerceCore.Application.DTOs;
using CommerceCore.Application.Services;
using CommerceCore.Domain.Entities;

namespace CommerceCore.AI.Evaluations;

/// <summary>
/// Foundational unit tests & Phase 4 AI Evaluation harness placeholder.
/// TODO: Phase 4 - Add Golden Dataset accuracy, faithfulness, and prompt-injection evaluation suites.
/// </summary>
public class InvoiceDiscrepancyEvaluationTests
{
    [Fact]
    public void Evaluate_ShouldCalculateExactOverchargeDiscrepancy_AgainstActiveSupplierAgreement()
    {
        var tenantId = Guid.NewGuid();
        var supplierId = Guid.NewGuid();
        var product = new Product
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Sku = "SKU-1042-PRO",
            Name = "Siemens S7-1200 Digital I/O Expansion",
            Category = "Automation",
            UnitPrice = 7850.00m
        };

        var agreement = new SupplierPriceAgreement
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            SupplierId = supplierId,
            ProductId = product.Id,
            Product = product,
            AgreedUnitPrice = 6400.00m,
            ValidUntil = DateTime.UtcNow.AddDays(30)
        };

        var extractedLines = new List<ExtractedInvoiceLineDto>
        {
            new("SKU-1042-PRO", "Siemens S7-1200 Expansion", 5, 6750.00m)
        };

        var (lines, totalBilled, totalAgreed, totalDiscrepancy) = InvoiceDiscrepancyCalculator.Evaluate(
            extractedLines,
            [agreement],
            [product],
            DateTime.UtcNow);

        Assert.Single(lines);
        Assert.True(lines[0].HasDiscrepancy);
        Assert.Equal(350.00m, lines[0].UnitVariance);
        Assert.Equal(1750.00m, totalDiscrepancy);
        Assert.Equal(33750.00m, totalBilled);
        Assert.Equal(32000.00m, totalAgreed);
    }
}
