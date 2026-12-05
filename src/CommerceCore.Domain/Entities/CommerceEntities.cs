using CommerceCore.Domain.Common;
using CommerceCore.Domain.Enums;

namespace CommerceCore.Domain.Entities;

public class Tenant : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public BusinessMode BusinessMode { get; set; }
    public string Currency { get; set; } = "EGP";
    public int DefaultReturnPolicyDays { get; set; } = 14;

    public ICollection<Branch> Branches { get; set; } = new List<Branch>();
    public ICollection<Supplier> Suppliers { get; set; } = new List<Supplier>();
    public ICollection<Product> Products { get; set; } = new List<Product>();
}

public class AppUser : BaseEntity
{
    public Guid? DefaultTenantId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Role { get; set; } = AppRoles.Cashier;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Branch : TenantEntity
{
    public string Name { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;

    public Tenant? Tenant { get; set; }
    public ICollection<BranchStock> Stocks { get; set; } = new List<BranchStock>();
}

public class Supplier : TenantEntity
{
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public int PaymentTermsDays { get; set; } = 30;

    public Tenant? Tenant { get; set; }
    public ICollection<SupplierPriceAgreement> PriceAgreements { get; set; } = new List<SupplierPriceAgreement>();
    public ICollection<SupplierInvoice> Invoices { get; set; } = new List<SupplierInvoice>();
}

public class Product : TenantEntity
{
    public string Sku { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public decimal UnitPrice { get; set; }
    public string Description { get; set; } = string.Empty;

    public Tenant? Tenant { get; set; }
    public ICollection<BranchStock> BranchStocks { get; set; } = new List<BranchStock>();
    public ICollection<SupplierPriceAgreement> PriceAgreements { get; set; } = new List<SupplierPriceAgreement>();
}

public class BranchStock : TenantEntity
{
    public Guid BranchId { get; set; }
    public Guid ProductId { get; set; }
    public int QuantityOnHand { get; set; }
    public int ReorderLevel { get; set; }

    public Branch? Branch { get; set; }
    public Product? Product { get; set; }

    public bool IsLowStock => QuantityOnHand < ReorderLevel;
}

public class SupplierPriceAgreement : TenantEntity
{
    public Guid SupplierId { get; set; }
    public Guid ProductId { get; set; }
    public decimal AgreedUnitPrice { get; set; }
    public DateTime ValidUntil { get; set; }

    public Supplier? Supplier { get; set; }
    public Product? Product { get; set; }
}

public class SupplierInvoice : TenantEntity
{
    public Guid SupplierId { get; set; }
    public string InvoiceNumber { get; set; } = string.Empty;
    public string RawFilePath { get; set; } = string.Empty;
    public InvoiceStatus Status { get; set; } = InvoiceStatus.PendingReview;
    public decimal TotalDiscrepancyAmount { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public Supplier? Supplier { get; set; }
    public ICollection<SupplierInvoiceItem> Items { get; set; } = new List<SupplierInvoiceItem>();
}

public class SupplierInvoiceItem : TenantEntity
{
    public Guid SupplierInvoiceId { get; set; }
    public Guid? ProductId { get; set; }
    public string Sku { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal BilledUnitPrice { get; set; }
    public decimal? AgreedUnitPrice { get; set; }
    public decimal DiscrepancyAmount { get; set; }

    public SupplierInvoice? SupplierInvoice { get; set; }
    public Product? Product { get; set; }
}

public class Order : TenantEntity
{
    public string CustomerName { get; set; } = string.Empty;
    public OrderChannel Channel { get; set; } = OrderChannel.Web;
    public OrderStatus Status { get; set; } = OrderStatus.Pending;
    public decimal TotalAmount { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public Tenant? Tenant { get; set; }
    public ICollection<OrderItem> Items { get; set; } = new List<OrderItem>();
}

public class OrderItem : TenantEntity
{
    public Guid OrderId { get; set; }
    public Guid? ProductId { get; set; }
    public string Sku { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal LineTotal { get; set; }

    public Order? Order { get; set; }
    public Product? Product { get; set; }
}

public class KnowledgeDocument : TenantEntity
{
    public Guid? BranchId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public DocumentType DocumentType { get; set; } = DocumentType.Policy;
    public bool IsIndexed { get; set; }
    public DateTime UploadedAt { get; set; } = DateTime.UtcNow;

    public Branch? Branch { get; set; }
}

public class PendingAgentAction : TenantEntity
{
    public string RequestedByUserId { get; set; } = string.Empty;
    public AgentActionType ActionType { get; set; }
    public string PayloadJson { get; set; } = "{}";
    public string ReasoningSummary { get; set; } = string.Empty;
    public AgentActionStatus Status { get; set; } = AgentActionStatus.Pending;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReviewedAt { get; set; }
    public string? ReviewedByUserId { get; set; }
    public string? ReviewNotes { get; set; }
    public string? ExecutionSummary { get; set; }
}

public class AiAuditLog : TenantEntity
{
    public string UserId { get; set; } = string.Empty;
    public string FeatureName { get; set; } = string.Empty;
    public string ModelName { get; set; } = string.Empty;
    public int InputTokens { get; set; }
    public int OutputTokens { get; set; }
    public decimal EstimatedCostUsd { get; set; }
    public int LatencyMs { get; set; }
    public bool IsCacheHit { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
