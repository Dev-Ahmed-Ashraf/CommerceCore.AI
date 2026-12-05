using CommerceCore.Application.DTOs;
using CommerceCore.Domain.Entities;

namespace CommerceCore.Application.Services;

/// <summary>
/// Real deterministic C# business engine that reconciles AI-extracted invoice lines
/// against active SupplierPriceAgreements and tenant product catalog records.
/// </summary>
public static class InvoiceDiscrepancyCalculator
{
    public static (IReadOnlyList<InvoiceDiscrepancyLineDto> Lines, decimal TotalBilled, decimal TotalAgreed, decimal TotalDiscrepancy) Evaluate(
        IEnumerable<ExtractedInvoiceLineDto> extractedItems,
        IReadOnlyList<SupplierPriceAgreement> supplierAgreements,
        IReadOnlyList<Product> tenantProducts,
        DateTime asOfUtc)
    {
        var activeAgreementsBySku = supplierAgreements
            .Where(a => a.ValidUntil >= asOfUtc && a.Product is not null)
            .GroupBy(a => NormalizeSku(a.Product!.Sku))
            .ToDictionary(
                g => g.Key,
                g => g.OrderByDescending(x => x.ValidUntil).First());

        var productsBySku = tenantProducts
            .GroupBy(p => NormalizeSku(p.Sku))
            .ToDictionary(g => g.Key, g => g.First());

        var evaluatedLines = new List<InvoiceDiscrepancyLineDto>();
        decimal totalBilled = 0m;
        decimal totalAgreed = 0m;
        decimal totalDiscrepancy = 0m;

        foreach (var item in extractedItems)
        {
            var normalizedSku = NormalizeSku(item.Sku);
            productsBySku.TryGetValue(normalizedSku, out var matchedProduct);
            activeAgreementsBySku.TryGetValue(normalizedSku, out var agreement);

            var lineBilled = decimal.Round(item.BilledUnitPrice * item.Quantity, 2, MidpointRounding.AwayFromZero);
            totalBilled += lineBilled;

            if (agreement is not null)
            {
                var agreedPrice = agreement.AgreedUnitPrice;
                var unitVariance = decimal.Round(item.BilledUnitPrice - agreedPrice, 2, MidpointRounding.AwayFromZero);
                var lineDiscrepancy = decimal.Round(unitVariance * item.Quantity, 2, MidpointRounding.AwayFromZero);
                var hasDiscrepancy = unitVariance != 0m;

                totalAgreed += decimal.Round(agreedPrice * item.Quantity, 2, MidpointRounding.AwayFromZero);
                if (lineDiscrepancy > 0m)
                {
                    totalDiscrepancy += lineDiscrepancy;
                }

                var statusLabel = unitVariance > 0m
                    ? $"Overcharged (+{unitVariance:N2}/unit vs agreement)"
                    : unitVariance < 0m
                        ? $"Underbilled ({unitVariance:N2}/unit below agreement)"
                        : "Matches Active Price Agreement";

                evaluatedLines.Add(new InvoiceDiscrepancyLineDto(
                    Sku: matchedProduct?.Sku ?? item.Sku,
                    Description: string.IsNullOrWhiteSpace(item.Description) ? matchedProduct?.Name ?? item.Sku : item.Description,
                    ProductId: matchedProduct?.Id ?? agreement.ProductId,
                    Quantity: item.Quantity,
                    BilledUnitPrice: item.BilledUnitPrice,
                    AgreedUnitPrice: agreedPrice,
                    UnitVariance: unitVariance,
                    LineDiscrepancyAmount: lineDiscrepancy,
                    HasDiscrepancy: hasDiscrepancy,
                    MatchStatus: statusLabel));
            }
            else if (matchedProduct is not null)
            {
                // Fallback reference when no active supplier agreement exists for this SKU
                totalAgreed += lineBilled;
                evaluatedLines.Add(new InvoiceDiscrepancyLineDto(
                    Sku: matchedProduct.Sku,
                    Description: string.IsNullOrWhiteSpace(item.Description) ? matchedProduct.Name : item.Description,
                    ProductId: matchedProduct.Id,
                    Quantity: item.Quantity,
                    BilledUnitPrice: item.BilledUnitPrice,
                    AgreedUnitPrice: null,
                    UnitVariance: 0m,
                    LineDiscrepancyAmount: 0m,
                    HasDiscrepancy: false,
                    MatchStatus: "Catalog SKU Matched (No Active Supplier Agreement)"));
            }
            else
            {
                totalAgreed += lineBilled;
                evaluatedLines.Add(new InvoiceDiscrepancyLineDto(
                    Sku: item.Sku,
                    Description: item.Description,
                    ProductId: null,
                    Quantity: item.Quantity,
                    BilledUnitPrice: item.BilledUnitPrice,
                    AgreedUnitPrice: null,
                    UnitVariance: 0m,
                    LineDiscrepancyAmount: 0m,
                    HasDiscrepancy: true,
                    MatchStatus: "Unrecognized SKU — Manual Verification Required"));
            }
        }

        return (evaluatedLines, totalBilled, totalAgreed, totalDiscrepancy);
    }

    private static string NormalizeSku(string sku) => (sku ?? string.Empty).Trim().ToUpperInvariant();
}
