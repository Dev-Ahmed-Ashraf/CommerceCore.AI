using CommerceCore.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CommerceCore.Infrastructure.Data.Persistence;

public class CommerceDbContext(DbContextOptions<CommerceDbContext> options) : DbContext(options)
{
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<AppUser> AppUsers => Set<AppUser>();
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<BranchStock> BranchStocks => Set<BranchStock>();
    public DbSet<SupplierPriceAgreement> SupplierPriceAgreements => Set<SupplierPriceAgreement>();
    public DbSet<SupplierInvoice> SupplierInvoices => Set<SupplierInvoice>();
    public DbSet<SupplierInvoiceItem> SupplierInvoiceItems => Set<SupplierInvoiceItem>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<KnowledgeDocument> KnowledgeDocuments => Set<KnowledgeDocument>();
    public DbSet<PendingAgentAction> PendingAgentActions => Set<PendingAgentAction>();
    public DbSet<AiAuditLog> AiAuditLogs => Set<AiAuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Tenant>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(160).IsRequired();
            e.Property(x => x.Currency).HasMaxLength(10).IsRequired();
            e.Property(x => x.BusinessMode).HasConversion<string>().HasMaxLength(32);
        });

        modelBuilder.Entity<AppUser>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.FullName).HasMaxLength(140).IsRequired();
            e.Property(x => x.Email).HasMaxLength(180).IsRequired();
            e.Property(x => x.Role).HasMaxLength(50).IsRequired();
            e.HasIndex(x => x.Email).IsUnique();
        });

        modelBuilder.Entity<Branch>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(140).IsRequired();
            e.Property(x => x.Location).HasMaxLength(240).IsRequired();
            e.HasIndex(x => x.TenantId);
            e.HasOne(x => x.Tenant)
                .WithMany(t => t.Branches)
                .HasForeignKey(x => x.TenantId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Supplier>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(180).IsRequired();
            e.Property(x => x.Email).HasMaxLength(180).IsRequired();
            e.HasIndex(x => x.TenantId);
            e.HasOne(x => x.Tenant)
                .WithMany(t => t.Suppliers)
                .HasForeignKey(x => x.TenantId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Product>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Sku).HasMaxLength(64).IsRequired();
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.Category).HasMaxLength(100).IsRequired();
            e.Property(x => x.Description).HasMaxLength(1000);
            e.Property(x => x.UnitPrice).HasColumnType("decimal(18,2)");
            e.HasIndex(x => new { x.TenantId, x.Sku }).IsUnique();
            e.HasOne(x => x.Tenant)
                .WithMany(t => t.Products)
                .HasForeignKey(x => x.TenantId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<BranchStock>(e =>
        {
            e.HasKey(x => x.Id);
            e.Ignore(x => x.IsLowStock);
            e.HasIndex(x => new { x.TenantId, x.BranchId, x.ProductId }).IsUnique();
            e.HasOne(x => x.Branch)
                .WithMany(b => b.Stocks)
                .HasForeignKey(x => x.BranchId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Product)
                .WithMany(p => p.BranchStocks)
                .HasForeignKey(x => x.ProductId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SupplierPriceAgreement>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.AgreedUnitPrice).HasColumnType("decimal(18,2)");
            e.HasIndex(x => new { x.TenantId, x.SupplierId, x.ProductId });
            e.HasOne(x => x.Supplier)
                .WithMany(s => s.PriceAgreements)
                .HasForeignKey(x => x.SupplierId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Product)
                .WithMany(p => p.PriceAgreements)
                .HasForeignKey(x => x.ProductId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SupplierInvoice>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.InvoiceNumber).HasMaxLength(80).IsRequired();
            e.Property(x => x.RawFilePath).HasMaxLength(500);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(40);
            e.Property(x => x.TotalDiscrepancyAmount).HasColumnType("decimal(18,2)");
            e.HasIndex(x => new { x.TenantId, x.InvoiceNumber });
            e.HasIndex(x => new { x.TenantId, x.SupplierId, x.InvoiceNumber })
                .IsUnique()
                .HasDatabaseName("IX_SupplierInvoices_TenantId_SupplierId_InvoiceNumber")
                .HasFilter("[InvoiceNumber] IS NOT NULL AND [InvoiceNumber] <> N'' AND [InvoiceNumber] <> N'UNKNOWN'");
            e.HasOne(x => x.Supplier)
                .WithMany(s => s.Invoices)
                .HasForeignKey(x => x.SupplierId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SupplierInvoiceItem>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Sku).HasMaxLength(64).IsRequired();
            e.Property(x => x.Description).HasMaxLength(300);
            e.Property(x => x.BilledUnitPrice).HasColumnType("decimal(18,2)");
            e.Property(x => x.AgreedUnitPrice).HasColumnType("decimal(18,2)");
            e.Property(x => x.DiscrepancyAmount).HasColumnType("decimal(18,2)");
            e.HasOne(x => x.SupplierInvoice)
                .WithMany(i => i.Items)
                .HasForeignKey(x => x.SupplierInvoiceId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product)
                .WithMany()
                .HasForeignKey(x => x.ProductId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Order>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.CustomerName).HasMaxLength(180).IsRequired();
            e.Property(x => x.Channel).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.TotalAmount).HasColumnType("decimal(18,2)");
            e.HasIndex(x => new { x.TenantId, x.CreatedAt });
            e.HasOne(x => x.Tenant)
                .WithMany()
                .HasForeignKey(x => x.TenantId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<OrderItem>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Sku).HasMaxLength(64).IsRequired();
            e.Property(x => x.ProductName).HasMaxLength(200).IsRequired();
            e.Property(x => x.UnitPrice).HasColumnType("decimal(18,2)");
            e.Property(x => x.LineTotal).HasColumnType("decimal(18,2)");
            e.HasOne(x => x.Order)
                .WithMany(o => o.Items)
                .HasForeignKey(x => x.OrderId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product)
                .WithMany()
                .HasForeignKey(x => x.ProductId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<KnowledgeDocument>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).HasMaxLength(220).IsRequired();
            e.Property(x => x.FileName).HasMaxLength(260).IsRequired();
            e.Property(x => x.DocumentType).HasConversion<string>().HasMaxLength(32);
            e.HasIndex(x => x.TenantId);
            e.HasOne(x => x.Branch)
                .WithMany()
                .HasForeignKey(x => x.BranchId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PendingAgentAction>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.RequestedByUserId).HasMaxLength(120).IsRequired();
            e.Property(x => x.ActionType).HasConversion<string>().HasMaxLength(50);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.ReasoningSummary).HasMaxLength(2000);
            e.Property(x => x.ReviewedByUserId).HasMaxLength(120);
            e.Property(x => x.ReviewNotes).HasMaxLength(1000);
            e.Property(x => x.ExecutionSummary).HasMaxLength(1000);
            e.HasIndex(x => new { x.TenantId, x.Status });
        });

        modelBuilder.Entity<AiAuditLog>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.UserId).HasMaxLength(120).IsRequired();
            e.Property(x => x.FeatureName).HasMaxLength(100).IsRequired();
            e.Property(x => x.ModelName).HasMaxLength(100).IsRequired();
            e.Property(x => x.EstimatedCostUsd).HasColumnType("decimal(18,6)");
            e.HasIndex(x => new { x.TenantId, x.CreatedAt });
        });
    }
}
