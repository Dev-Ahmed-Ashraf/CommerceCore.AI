namespace CommerceCore.Application.Common.Exceptions;

/// <summary>
/// Thrown when an incoming supplier invoice duplicates an existing invoice
/// for the same tenant, supplier, and normalized invoice number.
/// Mapped to HTTP 409 Conflict by GlobalExceptionHandler.
/// </summary>
public sealed class DuplicateSupplierInvoiceException(
    Guid existingInvoiceId,
    Guid tenantId,
    Guid supplierId,
    string invoiceNumber)
    : Exception($"Supplier invoice '{invoiceNumber}' has already been ingested for this supplier (Existing Invoice ID: {existingInvoiceId}).")
{
    public Guid ExistingInvoiceId { get; } = existingInvoiceId;
    public Guid TenantId { get; } = tenantId;
    public Guid SupplierId { get; } = supplierId;
    public string InvoiceNumber { get; } = invoiceNumber;
}
