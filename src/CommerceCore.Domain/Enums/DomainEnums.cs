namespace CommerceCore.Domain.Enums;

public enum BusinessMode
{
    B2B_ERP = 1,
    ECommerce = 2
}

public enum InvoiceStatus
{
    PendingReview = 1,
    DiscrepancyFound = 2,
    Approved = 3,
    DiscrepancyHold = 4
}

public enum OrderChannel
{
    WhatsApp = 1,
    Web = 2,
    B2BPortal = 3
}

public enum OrderStatus
{
    Pending = 1,
    Confirmed = 2,
    Processing = 3,
    Shipped = 4,
    Delivered = 5,
    Cancelled = 6
}

public enum DocumentType
{
    Policy = 1,
    Contract = 2,
    Catalog = 3
}

public enum AgentActionType
{
    CreatePurchaseOrder = 1,
    CreateSalesOrder = 2,
    ApproveReturn = 3,
    SendDiscrepancyEmail = 4
}

public enum AgentActionStatus
{
    Pending = 1,
    Approved = 2,
    Rejected = 3
}

public static class AppRoles
{
    public const string Admin = "Admin";
    public const string BranchManager = "BranchManager";
    public const string Cashier = "Cashier";

    public static readonly string[] All = [Admin, BranchManager, Cashier];
}
