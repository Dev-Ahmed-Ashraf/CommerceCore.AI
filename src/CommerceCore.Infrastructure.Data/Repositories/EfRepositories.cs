using CommerceCore.Application.Interfaces;
using CommerceCore.Domain.Entities;
using CommerceCore.Domain.Enums;
using CommerceCore.Infrastructure.Data.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CommerceCore.Infrastructure.Data.Repositories;

public sealed class TenantRepository(CommerceDbContext db) : ITenantRepository
{
    public async Task<IReadOnlyList<Tenant>> GetAllWithBranchesAsync(CancellationToken ct = default)
        => await db.Tenants
            .AsNoTracking()
            .Include(t => t.Branches)
            .OrderBy(t => t.Name)
            .ToListAsync(ct);

    public async Task<Tenant?> GetByIdAsync(Guid tenantId, CancellationToken ct = default)
        => await db.Tenants
            .AsNoTracking()
            .Include(t => t.Branches)
            .FirstOrDefaultAsync(t => t.Id == tenantId, ct);

    public async Task<IReadOnlyList<AppUser>> GetDemoUsersAsync(CancellationToken ct = default)
        => await db.AppUsers
            .AsNoTracking()
            .Where(u => u.IsActive)
            .OrderBy(u => u.Role)
            .ToListAsync(ct);
}

public sealed class ProductRepository(CommerceDbContext db) : IProductRepository
{
    public async Task<IReadOnlyList<Product>> GetByTenantWithStocksAsync(
        Guid tenantId,
        string? search = null,
        CancellationToken ct = default)
    {
        var query = db.Products
            .AsNoTracking()
            .Include(p => p.BranchStocks)
                .ThenInclude(bs => bs.Branch)
            .Where(p => p.TenantId == tenantId);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(p =>
                p.Sku.Contains(term) ||
                p.Name.Contains(term) ||
                p.Category.Contains(term));
        }

        return await query
            .OrderBy(p => p.Sku)
            .ToListAsync(ct);
    }

    public async Task<Product?> GetBySkuAsync(Guid tenantId, string sku, CancellationToken ct = default)
    {
        var normalized = sku.Trim().ToUpperInvariant();
        return await db.Products
            .AsNoTracking()
            .Include(p => p.BranchStocks)
            .FirstOrDefaultAsync(p => p.TenantId == tenantId && p.Sku.ToUpper() == normalized, ct);
    }
}

public sealed class SupplierRepository(CommerceDbContext db) : ISupplierRepository
{
    public async Task<IReadOnlyList<Supplier>> GetByTenantAsync(Guid tenantId, CancellationToken ct = default)
        => await db.Suppliers
            .AsNoTracking()
            .Where(s => s.TenantId == tenantId)
            .OrderBy(s => s.Name)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<SupplierPriceAgreement>> GetPriceAgreementsAsync(
        Guid tenantId,
        Guid? supplierId = null,
        CancellationToken ct = default)
    {
        var query = db.SupplierPriceAgreements
            .AsNoTracking()
            .Include(a => a.Supplier)
            .Include(a => a.Product)
            .Where(a => a.TenantId == tenantId);

        if (supplierId.HasValue)
        {
            query = query.Where(a => a.SupplierId == supplierId.Value);
        }

        return await query
            .OrderBy(a => a.Supplier!.Name)
            .ThenBy(a => a.Product!.Sku)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<SupplierInvoice>> GetInvoicesAsync(Guid tenantId, CancellationToken ct = default)
        => await db.SupplierInvoices
            .AsNoTracking()
            .Include(i => i.Supplier)
            .Include(i => i.Items)
            .Where(i => i.TenantId == tenantId)
            .OrderByDescending(i => i.CreatedAt)
            .Take(50)
            .ToListAsync(ct);

    public async Task<SupplierInvoice?> GetInvoiceByNumberAsync(Guid tenantId, string invoiceNumber, CancellationToken ct = default)
    {
        var normalized = invoiceNumber.Trim().ToUpperInvariant();
        return await db.SupplierInvoices
            .FirstOrDefaultAsync(i => i.TenantId == tenantId && i.InvoiceNumber.ToUpper() == normalized, ct);
    }

    public async Task<SupplierInvoice?> GetInvoiceBySupplierAndNumberAsync(
        Guid tenantId,
        Guid supplierId,
        string invoiceNumber,
        CancellationToken ct = default)
    {
        var normalized = invoiceNumber.Trim().ToUpperInvariant();
        return await db.SupplierInvoices
            .AsNoTracking()
            .FirstOrDefaultAsync(
                i => i.TenantId == tenantId
                    && i.SupplierId == supplierId
                    && i.InvoiceNumber == normalized,
                ct);
    }

    public async Task AddInvoiceAsync(SupplierInvoice invoice, CancellationToken ct = default)
        => await db.SupplierInvoices.AddAsync(invoice, ct);
}

public sealed class OrderRepository(CommerceDbContext db) : IOrderRepository
{
    public async Task<IReadOnlyList<Order>> GetByTenantAsync(Guid tenantId, CancellationToken ct = default)
        => await db.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .Where(o => o.TenantId == tenantId)
            .OrderByDescending(o => o.CreatedAt)
            .ToListAsync(ct);

    public async Task AddAsync(Order order, CancellationToken ct = default)
        => await db.Orders.AddAsync(order, ct);
}

public sealed class KnowledgeDocumentRepository(CommerceDbContext db) : IKnowledgeDocumentRepository
{
    public async Task<IReadOnlyList<KnowledgeDocument>> GetByTenantAsync(Guid tenantId, CancellationToken ct = default)
        => await db.KnowledgeDocuments
            .AsNoTracking()
            .Include(d => d.Branch)
            .Where(d => d.TenantId == tenantId)
            .OrderByDescending(d => d.UploadedAt)
            .ToListAsync(ct);

    public async Task<KnowledgeDocument?> GetByIdAsync(Guid tenantId, Guid documentId, CancellationToken ct = default)
        => await db.KnowledgeDocuments
            .FirstOrDefaultAsync(d => d.TenantId == tenantId && d.Id == documentId, ct);

    public async Task AddAsync(KnowledgeDocument document, CancellationToken ct = default)
        => await db.KnowledgeDocuments.AddAsync(document, ct);
}

public sealed class PendingAgentActionRepository(CommerceDbContext db) : IPendingAgentActionRepository
{
    public async Task<IReadOnlyList<PendingAgentAction>> GetByTenantAsync(
        Guid tenantId,
        AgentActionStatus? status = null,
        CancellationToken ct = default)
    {
        var query = db.PendingAgentActions
            .AsNoTracking()
            .Where(a => a.TenantId == tenantId);

        if (status.HasValue)
        {
            query = query.Where(a => a.Status == status.Value);
        }

        return await query
            .OrderBy(a => a.Status == AgentActionStatus.Pending ? 0 : 1)
            .ThenByDescending(a => a.CreatedAt)
            .ToListAsync(ct);
    }

    public async Task<PendingAgentAction?> GetByIdAsync(Guid tenantId, Guid actionId, CancellationToken ct = default)
        => await db.PendingAgentActions
            .FirstOrDefaultAsync(a => a.TenantId == tenantId && a.Id == actionId, ct);

    public async Task AddAsync(PendingAgentAction action, CancellationToken ct = default)
        => await db.PendingAgentActions.AddAsync(action, ct);
}

public sealed class AiAuditLogRepository(CommerceDbContext db) : IAiAuditLogRepository
{
    public async Task<IReadOnlyList<AiAuditLog>> GetByTenantAsync(Guid tenantId, int take = 100, CancellationToken ct = default)
        => await db.AiAuditLogs
            .AsNoTracking()
            .Where(l => l.TenantId == tenantId)
            .OrderByDescending(l => l.CreatedAt)
            .Take(take)
            .ToListAsync(ct);

    public async Task<decimal> GetTodaySpendUsdAsync(Guid tenantId, CancellationToken ct = default)
    {
        var utcTodayStart = DateTime.UtcNow.Date;
        return await db.AiAuditLogs
            .AsNoTracking()
            .Where(l => l.TenantId == tenantId && l.CreatedAt >= utcTodayStart)
            .SumAsync(l => (decimal?)l.EstimatedCostUsd, ct) ?? 0m;
    }

    public async Task AddAsync(AiAuditLog auditLog, CancellationToken ct = default)
        => await db.AiAuditLogs.AddAsync(auditLog, ct);
}

public sealed class UnitOfWork(CommerceDbContext db) : IUnitOfWork
{
    public Task<int> SaveChangesAsync(CancellationToken ct = default)
        => db.SaveChangesAsync(ct);
}
