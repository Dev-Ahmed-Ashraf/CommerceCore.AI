using CommerceCore.Domain.Entities;
using CommerceCore.Domain.Enums;

namespace CommerceCore.Application.Interfaces;

public interface ITenantContext
{
    Guid TenantId { get; }
    string UserId { get; }
    string UserRole { get; }
}

public interface ITenantRepository
{
    Task<IReadOnlyList<Tenant>> GetAllWithBranchesAsync(CancellationToken ct = default);
    Task<Tenant?> GetByIdAsync(Guid tenantId, CancellationToken ct = default);
    Task<IReadOnlyList<AppUser>> GetDemoUsersAsync(CancellationToken ct = default);
}

public interface IProductRepository
{
    Task<IReadOnlyList<Product>> GetByTenantWithStocksAsync(Guid tenantId, string? search = null, CancellationToken ct = default);
    Task<Product?> GetBySkuAsync(Guid tenantId, string sku, CancellationToken ct = default);
}

public interface ISupplierRepository
{
    Task<IReadOnlyList<Supplier>> GetByTenantAsync(Guid tenantId, CancellationToken ct = default);
    Task<IReadOnlyList<SupplierPriceAgreement>> GetPriceAgreementsAsync(Guid tenantId, Guid? supplierId = null, CancellationToken ct = default);
    Task<IReadOnlyList<SupplierInvoice>> GetInvoicesAsync(Guid tenantId, CancellationToken ct = default);
    Task<SupplierInvoice?> GetInvoiceByNumberAsync(Guid tenantId, string invoiceNumber, CancellationToken ct = default);
    Task<SupplierInvoice?> GetInvoiceBySupplierAndNumberAsync(Guid tenantId, Guid supplierId, string invoiceNumber, CancellationToken ct = default);
    Task AddInvoiceAsync(SupplierInvoice invoice, CancellationToken ct = default);
}

public interface IOrderRepository
{
    Task<IReadOnlyList<Order>> GetByTenantAsync(Guid tenantId, CancellationToken ct = default);
    Task AddAsync(Order order, CancellationToken ct = default);
}

public interface IKnowledgeDocumentRepository
{
    Task<IReadOnlyList<KnowledgeDocument>> GetByTenantAsync(Guid tenantId, CancellationToken ct = default);
    Task<KnowledgeDocument?> GetByIdAsync(Guid tenantId, Guid documentId, CancellationToken ct = default);
    Task AddAsync(KnowledgeDocument document, CancellationToken ct = default);
}

public interface IPendingAgentActionRepository
{
    Task<IReadOnlyList<PendingAgentAction>> GetByTenantAsync(Guid tenantId, AgentActionStatus? status = null, CancellationToken ct = default);
    Task<PendingAgentAction?> GetByIdAsync(Guid tenantId, Guid actionId, CancellationToken ct = default);
    Task AddAsync(PendingAgentAction action, CancellationToken ct = default);
}

public interface IAiAuditLogRepository
{
    Task<IReadOnlyList<AiAuditLog>> GetByTenantAsync(Guid tenantId, int take = 100, CancellationToken ct = default);
    Task<decimal> GetTodaySpendUsdAsync(Guid tenantId, CancellationToken ct = default);
    Task AddAsync(AiAuditLog auditLog, CancellationToken ct = default);
}

public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
