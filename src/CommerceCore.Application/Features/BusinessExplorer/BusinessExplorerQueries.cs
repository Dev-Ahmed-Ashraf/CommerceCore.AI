using CommerceCore.Application.DTOs;
using CommerceCore.Application.Interfaces;
using MediatR;

namespace CommerceCore.Application.Features.BusinessExplorer;

// 1. Tenants & Demo Users
public record GetTenantsQuery : IRequest<IReadOnlyList<TenantDto>>;

public sealed class GetTenantsQueryHandler(ITenantRepository tenantRepository)
    : IRequestHandler<GetTenantsQuery, IReadOnlyList<TenantDto>>
{
    public async Task<IReadOnlyList<TenantDto>> Handle(GetTenantsQuery request, CancellationToken ct)
    {
        var tenants = await tenantRepository.GetAllWithBranchesAsync(ct);
        return tenants
            .Select(t => new TenantDto(
                t.Id,
                t.Name,
                t.BusinessMode.ToString(),
                t.Currency,
                t.DefaultReturnPolicyDays,
                t.Branches
                    .OrderBy(b => b.Name)
                    .Select(b => new BranchDto(b.Id, b.TenantId, b.Name, b.Location))
                    .ToList()))
            .ToList();
    }
}

public record GetDemoUsersQuery : IRequest<IReadOnlyList<DemoUserDto>>;

public sealed class GetDemoUsersQueryHandler(ITenantRepository tenantRepository)
    : IRequestHandler<GetDemoUsersQuery, IReadOnlyList<DemoUserDto>>
{
    public async Task<IReadOnlyList<DemoUserDto>> Handle(GetDemoUsersQuery request, CancellationToken ct)
    {
        var users = await tenantRepository.GetDemoUsersAsync(ct);
        return users
            .Select(u => new DemoUserDto(u.Id, u.FullName, u.Email, u.Role, u.DefaultTenantId))
            .ToList();
    }
}

// 2. Products & Branch Stocks
public record GetProductsAndStocksQuery(Guid TenantId, string? Search = null, bool LowStockOnly = false)
    : IRequest<IReadOnlyList<ProductStockSummaryDto>>;

public sealed class GetProductsAndStocksQueryHandler(IProductRepository productRepository)
    : IRequestHandler<GetProductsAndStocksQuery, IReadOnlyList<ProductStockSummaryDto>>
{
    public async Task<IReadOnlyList<ProductStockSummaryDto>> Handle(GetProductsAndStocksQuery request, CancellationToken ct)
    {
        var products = await productRepository.GetByTenantWithStocksAsync(request.TenantId, request.Search, ct);

        var mapped = products.Select(p =>
        {
            var stocks = p.BranchStocks
                .OrderBy(bs => bs.Branch?.Name)
                .Select(bs => new BranchStockItemDto(
                    bs.Id,
                    bs.BranchId,
                    bs.Branch?.Name ?? "Warehouse",
                    bs.Branch?.Location ?? "-",
                    p.Id,
                    p.Sku,
                    p.Name,
                    bs.QuantityOnHand,
                    bs.ReorderLevel,
                    bs.IsLowStock))
                .ToList();

            var totalQty = stocks.Sum(s => s.QuantityOnHand);
            var hasLowStock = stocks.Any(s => s.IsLowStock);

            return new ProductStockSummaryDto(
                p.Id,
                p.TenantId,
                p.Sku,
                p.Name,
                p.Category,
                p.UnitPrice,
                p.Description,
                totalQty,
                hasLowStock,
                stocks);
        });

        if (request.LowStockOnly)
        {
            mapped = mapped.Where(p => p.HasLowStock);
        }

        return mapped
            .OrderByDescending(p => p.HasLowStock)
            .ThenBy(p => p.Sku)
            .ToList();
    }
}

// 3. Suppliers & Price Agreements
public record GetSuppliersExplorerQuery(Guid TenantId) : IRequest<SuppliersExplorerDto>;

public sealed class GetSuppliersExplorerQueryHandler(ISupplierRepository supplierRepository)
    : IRequestHandler<GetSuppliersExplorerQuery, SuppliersExplorerDto>
{
    public async Task<SuppliersExplorerDto> Handle(GetSuppliersExplorerQuery request, CancellationToken ct)
    {
        var suppliers = await supplierRepository.GetByTenantAsync(request.TenantId, ct);
        var agreements = await supplierRepository.GetPriceAgreementsAsync(request.TenantId, null, ct);
        var invoices = await supplierRepository.GetInvoicesAsync(request.TenantId, ct);
        var now = DateTime.UtcNow;

        var supplierDtos = suppliers.Select(s => new SupplierDto(
            s.Id,
            s.TenantId,
            s.Name,
            s.Email,
            s.PaymentTermsDays,
            agreements.Count(a => a.SupplierId == s.Id && a.ValidUntil >= now)))
            .ToList();

        var agreementDtos = agreements.Select(a => new SupplierPriceAgreementDto(
            a.Id,
            a.SupplierId,
            a.Supplier?.Name ?? "Unknown Supplier",
            a.ProductId,
            a.Product?.Sku ?? "-",
            a.Product?.Name ?? "-",
            a.Product?.UnitPrice ?? 0m,
            a.AgreedUnitPrice,
            a.ValidUntil,
            a.ValidUntil < now))
            .ToList();

        var invoiceDtos = invoices.Select(inv => new SupplierInvoiceSummaryDto(
            inv.Id,
            inv.SupplierId,
            inv.Supplier?.Name ?? "Unknown Supplier",
            inv.InvoiceNumber,
            inv.Status.ToString(),
            inv.TotalDiscrepancyAmount,
            inv.Items.Count,
            inv.CreatedAt))
            .ToList();

        return new SuppliersExplorerDto(supplierDtos, agreementDtos, invoiceDtos);
    }
}

// 4. Orders
public record GetOrdersQuery(Guid TenantId) : IRequest<IReadOnlyList<OrderDto>>;

public sealed class GetOrdersQueryHandler(IOrderRepository orderRepository)
    : IRequestHandler<GetOrdersQuery, IReadOnlyList<OrderDto>>
{
    public async Task<IReadOnlyList<OrderDto>> Handle(GetOrdersQuery request, CancellationToken ct)
    {
        var orders = await orderRepository.GetByTenantAsync(request.TenantId, ct);
        return orders.Select(o => new OrderDto(
            o.Id,
            o.TenantId,
            o.CustomerName,
            o.Channel.ToString(),
            o.Status.ToString(),
            o.TotalAmount,
            o.CreatedAt,
            o.Items.Select(i => new OrderItemDto(
                i.Id,
                i.ProductId,
                i.Sku,
                i.ProductName,
                i.Quantity,
                i.UnitPrice,
                i.LineTotal)).ToList()))
            .ToList();
    }
}
