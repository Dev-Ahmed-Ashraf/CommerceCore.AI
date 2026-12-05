using CommerceCore.Application.Interfaces.AI;
using Microsoft.Extensions.Logging;

namespace CommerceCore.Infrastructure.AI.Agents;

/// <summary>
/// Simulated supplier notification dispatcher for local/dev environments without SMTP.
/// Logs structured dispatch details and returns a deterministic receipt ID (`EMAIL-YYYYMMDD-XXXX`).
/// </summary>
public sealed class SimulatedSupplierNotificationService(
    ILogger<SimulatedSupplierNotificationService> logger) : ISupplierNotificationService
{
    public Task<string> SendDiscrepancyNoticeAsync(
        Guid tenantId,
        string supplierEmail,
        string invoiceNumber,
        string sku,
        decimal totalOvercharge,
        CancellationToken ct = default)
    {
        var shortHash = Math.Abs(HashCode.Combine(tenantId, invoiceNumber, sku)).ToString("X4");
        var receiptId = $"EMAIL-{DateTime.UtcNow:yyyyMMdd}-{shortHash}";

        logger.LogInformation(
            "[HITL Supplier Notification] Receipt={ReceiptId} Tenant={TenantId} To={SupplierEmail} Invoice={InvoiceNumber} Sku={Sku} Overcharge={TotalOvercharge:N2}",
            receiptId,
            tenantId,
            string.IsNullOrWhiteSpace(supplierEmail) ? "(no email on file)" : supplierEmail,
            invoiceNumber,
            sku,
            totalOvercharge);

        return Task.FromResult(receiptId);
    }
}
