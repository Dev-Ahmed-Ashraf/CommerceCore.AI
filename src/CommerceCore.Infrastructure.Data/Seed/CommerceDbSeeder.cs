using CommerceCore.Domain.Entities;
using CommerceCore.Domain.Enums;
using CommerceCore.Infrastructure.Data.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CommerceCore.Infrastructure.Data.Seed;

public static class CommerceDbSeeder
{
    public static readonly Guid DeltaTenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid CairoTechTenantId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    public static async Task MigrateAndSeedAsync(CommerceDbContext db, ILogger logger, CancellationToken ct = default)
    {
        await db.Database.MigrateAsync(ct);

        if (await db.Tenants.AnyAsync(ct))
        {
            logger.LogInformation("Database already seeded. Skipping seed execution.");
            return;
        }

        logger.LogInformation("Seeding multi-tenant foundational data for CommerceCore.AI...");
        var now = DateTime.UtcNow;

        // ------------------------------------------------------------------
        // 1. Seed 3 Demo Users (Admin, BranchManager, Cashier)
        // ------------------------------------------------------------------
        var demoUsers = new List<AppUser>
        {
            new()
            {
                Id = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001"),
                DefaultTenantId = DeltaTenantId,
                FullName = "Ahmed Ashraf",
                Email = "admin@commercecore.ai",
                Role = AppRoles.Admin,
                IsActive = true,
                CreatedAt = now.AddDays(-60)
            },
            new()
            {
                Id = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000002"),
                DefaultTenantId = DeltaTenantId,
                FullName = "Nadia El-Sayed",
                Email = "manager@commercecore.ai",
                Role = AppRoles.BranchManager,
                IsActive = true,
                CreatedAt = now.AddDays(-45)
            },
            new()
            {
                Id = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000003"),
                DefaultTenantId = CairoTechTenantId,
                FullName = "Karim Mostafa",
                Email = "cashier@commercecore.ai",
                Role = AppRoles.Cashier,
                IsActive = true,
                CreatedAt = now.AddDays(-30)
            }
        };
        await db.AppUsers.AddRangeAsync(demoUsers, ct);

        // ------------------------------------------------------------------
        // 2. Tenant 1: "Delta Trading & Distribution" (B2B_ERP)
        // ------------------------------------------------------------------
        var deltaTenant = new Tenant
        {
            Id = DeltaTenantId,
            Name = "Delta Trading & Distribution",
            BusinessMode = BusinessMode.B2B_ERP,
            Currency = "EGP",
            DefaultReturnPolicyDays = 30
        };

        var deltaCairoBranch = new Branch
        {
            Id = Guid.Parse("11111111-bbbb-0000-0000-000000000001"),
            TenantId = DeltaTenantId,
            Name = "Cairo Branch",
            Location = "10th of Ramadan Industrial Zone, Cairo"
        };

        var deltaAlexBranch = new Branch
        {
            Id = Guid.Parse("11111111-bbbb-0000-0000-000000000002"),
            TenantId = DeltaTenantId,
            Name = "Alexandria Branch",
            Location = "Borg El Arab Logistics Park, Alexandria"
        };

        var deltaSuppliers = new List<Supplier>
        {
            new()
            {
                Id = Guid.Parse("11111111-cccc-0000-0000-000000000001"),
                TenantId = DeltaTenantId,
                Name = "Nile Industrial Supplies Co.",
                Email = "orders@nileindustrial.eg",
                PaymentTermsDays = 45
            },
            new()
            {
                Id = Guid.Parse("11111111-cccc-0000-0000-000000000002"),
                TenantId = DeltaTenantId,
                Name = "Al-Ahram Packaging & Heavy Hardware",
                Email = "billing@alahrampack.eg",
                PaymentTermsDays = 30
            },
            new()
            {
                Id = Guid.Parse("11111111-cccc-0000-0000-000000000003"),
                TenantId = DeltaTenantId,
                Name = "Mediterranean Electrical Wholesale",
                Email = "enterprise@medelectric.eg",
                PaymentTermsDays = 60
            }
        };

        // 15 B2B ERP Products (including SKU-1042-PRO and 3 intentionally below ReorderLevel)
        (string Sku, string Name, string Category, decimal Price, string Desc, int CairoQty, int AlexQty, int Reorder)[] deltaProductSpecs =
        [
            ("SKU-1001-PRO", "Industrial Hydraulic Valve 2-Inch", "Hydraulics", 2450.00m, "High-pressure brass/steel hydraulic control valve for industrial lines.", 85, 60, 30),
            ("SKU-1004-PRO", "3-Phase ABB Contactor 65A", "Electrical", 1890.00m, "Heavy-duty DIN-rail 3-phase contactor for motor control panels.", 6, 9, 25),       // LOW STOCK #1
            ("SKU-1008-PRO", "Heavy Stretch Pallet Wrap (Box of 6)", "Packaging", 1120.00m, "23-micron industrial stretch wrap rolls for warehouse palletizing.", 140, 95, 40),
            ("SKU-1011-PRO", "SKF Deep Groove Bearing 6208-2RS", "Bearings", 485.00m, "Sealed high-speed industrial ball bearing for conveyor assemblies.", 11, 14, 30),     // LOW STOCK #2
            ("SKU-1015-PRO", "Pneumatic Air Cylinder 50x200mm", "Pneumatics", 3150.00m, "Double-acting aluminum pneumatic actuator with magnetic piston.", 44, 32, 20),
            ("SKU-1019-PRO", "Shielded Control Cable 4x2.5mm (100m)", "Electrical", 4600.00m, "Flame-retardant copper control cable roll for factory automation.", 52, 38, 25),
            ("SKU-1022-PRO", "Galvanized Steel Strapping Coil 19mm", "Packaging", 2780.00m, "High-tensile strapping coil for heavy export crates.", 64, 48, 25),
            ("SKU-1025-PRO", "Digital Differential Pressure Gauge", "Instrumentation", 3900.00m, "IP65 backlit pressure transmitter for HVAC and cleanrooms.", 30, 22, 15),
            ("SKU-1029-PRO", "Polyurethane Forklift Load Wheel Set", "Material Handling", 2250.00m, "Non-marking high-load replacement wheel kit for reach trucks.", 38, 26, 15),
            ("SKU-1033-PRO", "Industrial Thermal Transfer Ribbon (12pk)", "Barcode & Labeling", 1680.00m, "Resin-enhanced wax ribbon for warehouse pallet labels.", 90, 70, 35),
            ("SKU-1036-PRO", "Stainless Braided Hose Assembly 1m", "Hydraulics", 1340.00m, "PTFE-lined stainless steel flexible hose with BSP fittings.", 75, 50, 30),
            ("SKU-1042-PRO", "Siemens S7-1200 Digital I/O Expansion", "Automation", 7850.00m, "16DI/16DO PLC expansion module for manufacturing lines.", 4, 7, 20),             // LOW STOCK #3
            ("SKU-1048-PRO", "Heavy-Duty Euro Pallet HDPE 1200x800", "Material Handling", 1550.00m, "Rackable food-grade HDPE industrial pallet (static load 4000kg).", 110, 85, 40),
            ("SKU-1051-PRO", "Circuit Breaker MCCB 3P 160A", "Electrical", 5200.00m, "Molded case circuit breaker 36kA breaking capacity.", 42, 31, 20),
            ("SKU-1055-PRO", "Viton O-Ring Maintenance Master Kit", "Hydraulics", 960.00m, "382-piece high-temperature fluorocarbon seal assortment.", 68, 55, 25)
        ];

        var deltaProducts = new List<Product>();
        var deltaStocks = new List<BranchStock>();

        for (int i = 0; i < deltaProductSpecs.Length; i++)
        {
            var spec = deltaProductSpecs[i];
            var prod = new Product
            {
                Id = Guid.Parse($"11111111-dddd-0000-0000-{(i + 1):D12}"),
                TenantId = DeltaTenantId,
                Sku = spec.Sku,
                Name = spec.Name,
                Category = spec.Category,
                UnitPrice = spec.Price,
                Description = spec.Desc
            };
            deltaProducts.Add(prod);

            deltaStocks.Add(new BranchStock
            {
                TenantId = DeltaTenantId,
                BranchId = deltaCairoBranch.Id,
                ProductId = prod.Id,
                QuantityOnHand = spec.CairoQty,
                ReorderLevel = spec.Reorder
            });

            deltaStocks.Add(new BranchStock
            {
                TenantId = DeltaTenantId,
                BranchId = deltaAlexBranch.Id,
                ProductId = prod.Id,
                QuantityOnHand = spec.AlexQty,
                ReorderLevel = spec.Reorder
            });
        }

        // Supplier Price Agreements for Delta Trading (used by deterministic discrepancy engine!)
        var deltaAgreements = new List<SupplierPriceAgreement>
        {
            // Nile Industrial Supplies Co.
            new() { TenantId = DeltaTenantId, SupplierId = deltaSuppliers[0].Id, ProductId = deltaProducts[0].Id, AgreedUnitPrice = 1950.00m, ValidUntil = now.AddMonths(8) },  // SKU-1001-PRO
            new() { TenantId = DeltaTenantId, SupplierId = deltaSuppliers[0].Id, ProductId = deltaProducts[3].Id, AgreedUnitPrice = 370.00m, ValidUntil = now.AddMonths(8) },   // SKU-1011-PRO
            new() { TenantId = DeltaTenantId, SupplierId = deltaSuppliers[0].Id, ProductId = deltaProducts[4].Id, AgreedUnitPrice = 2550.00m, ValidUntil = now.AddMonths(6) },  // SKU-1015-PRO
            new() { TenantId = DeltaTenantId, SupplierId = deltaSuppliers[0].Id, ProductId = deltaProducts[10].Id, AgreedUnitPrice = 1050.00m, ValidUntil = now.AddMonths(10) }, // SKU-1036-PRO

            // Al-Ahram Packaging & Heavy Hardware
            new() { TenantId = DeltaTenantId, SupplierId = deltaSuppliers[1].Id, ProductId = deltaProducts[2].Id, AgreedUnitPrice = 890.00m, ValidUntil = now.AddMonths(9) },   // SKU-1008-PRO
            new() { TenantId = DeltaTenantId, SupplierId = deltaSuppliers[1].Id, ProductId = deltaProducts[6].Id, AgreedUnitPrice = 2200.00m, ValidUntil = now.AddMonths(9) },  // SKU-1022-PRO
            new() { TenantId = DeltaTenantId, SupplierId = deltaSuppliers[1].Id, ProductId = deltaProducts[9].Id, AgreedUnitPrice = 1320.00m, ValidUntil = now.AddMonths(6) },  // SKU-1033-PRO
            new() { TenantId = DeltaTenantId, SupplierId = deltaSuppliers[1].Id, ProductId = deltaProducts[12].Id, AgreedUnitPrice = 1210.00m, ValidUntil = now.AddMonths(12) }, // SKU-1048-PRO

            // Mediterranean Electrical Wholesale
            new() { TenantId = DeltaTenantId, SupplierId = deltaSuppliers[2].Id, ProductId = deltaProducts[1].Id, AgreedUnitPrice = 1480.00m, ValidUntil = now.AddMonths(7) },  // SKU-1004-PRO
            new() { TenantId = DeltaTenantId, SupplierId = deltaSuppliers[2].Id, ProductId = deltaProducts[5].Id, AgreedUnitPrice = 3750.00m, ValidUntil = now.AddMonths(7) },  // SKU-1019-PRO
            new() { TenantId = DeltaTenantId, SupplierId = deltaSuppliers[2].Id, ProductId = deltaProducts[11].Id, AgreedUnitPrice = 6400.00m, ValidUntil = now.AddMonths(11) }, // SKU-1042-PRO
            new() { TenantId = DeltaTenantId, SupplierId = deltaSuppliers[2].Id, ProductId = deltaProducts[13].Id, AgreedUnitPrice = 4150.00m, ValidUntil = now.AddMonths(11) }  // SKU-1051-PRO
        };

        // Seed 1 historical SupplierInvoice with a real price discrepancy in Delta Trading
        var sampleDeltaInvoice = new SupplierInvoice
        {
            TenantId = DeltaTenantId,
            SupplierId = deltaSuppliers[0].Id,
            InvoiceNumber = "INV-NILE-2026-0891",
            RawFilePath = "uploads/invoices/seed/INV-NILE-2026-0891.pdf",
            Status = InvoiceStatus.DiscrepancyFound,
            TotalDiscrepancyAmount = 3500.00m,
            CreatedAt = now.AddDays(-3),
            Items = new List<SupplierInvoiceItem>
            {
                new()
                {
                    TenantId = DeltaTenantId,
                    ProductId = deltaProducts[0].Id,
                    Sku = "SKU-1001-PRO",
                    Description = "Industrial Hydraulic Valve 2-Inch",
                    Quantity = 20,
                    BilledUnitPrice = 2125.00m,
                    AgreedUnitPrice = 1950.00m,
                    DiscrepancyAmount = 3500.00m
                },
                new()
                {
                    TenantId = DeltaTenantId,
                    ProductId = deltaProducts[3].Id,
                    Sku = "SKU-1011-PRO",
                    Description = "SKF Deep Groove Bearing 6208-2RS",
                    Quantity = 50,
                    BilledUnitPrice = 370.00m,
                    AgreedUnitPrice = 370.00m,
                    DiscrepancyAmount = 0.00m
                }
            }
        };

        // Seed 3 B2B Orders for Delta Trading so Orders tab in B2B mode is populated too
        var deltaOrders = new List<Order>
        {
            CreateOrder(DeltaTenantId, "Arabian Cement Manufacturing SAE", OrderChannel.B2BPortal, OrderStatus.Delivered, now.AddDays(-5),
                (deltaProducts[0], 10), (deltaProducts[5], 4)),
            CreateOrder(DeltaTenantId, "Sadat City Food Processing Co.", OrderChannel.WhatsApp, OrderStatus.Processing, now.AddDays(-2),
                (deltaProducts[2], 15), (deltaProducts[12], 20)),
            CreateOrder(DeltaTenantId, "Alexandria Marine Engineering", OrderChannel.B2BPortal, OrderStatus.Confirmed, now.AddHours(-14),
                (deltaProducts[11], 2), (deltaProducts[13], 5))
        };

        // ------------------------------------------------------------------
        // 3. Tenant 2: "CairoTech Store" (ECommerce)
        // ------------------------------------------------------------------
        var cairoTechTenant = new Tenant
        {
            Id = CairoTechTenantId,
            Name = "CairoTech Store",
            BusinessMode = BusinessMode.ECommerce,
            Currency = "EGP",
            DefaultReturnPolicyDays = 14
        };

        var cairoTechWarehouse = new Branch
        {
            Id = Guid.Parse("22222222-bbbb-0000-0000-000000000001"),
            TenantId = CairoTechTenantId,
            Name = "New Cairo Main Fulfillment Warehouse",
            Location = "Fifth Settlement Logistics Hub, New Cairo"
        };

        var cairoTechSupplier = new Supplier
        {
            Id = Guid.Parse("22222222-cccc-0000-0000-000000000001"),
            TenantId = CairoTechTenantId,
            Name = "MENA Tech Authorized Distributors",
            Email = "b2b@menatechdist.eg",
            PaymentTermsDays = 30
        };

        // 15 Electronics Products for CairoTech Store
        (string Sku, string Name, string Category, decimal Price, string Desc, int Qty, int Reorder)[] cairoTechSpecs =
        [
            ("CT-LAP-401", "ASUS ROG Zephyrus G16 OLED (RTX 4070)", "Laptops", 94999.00m, "16-inch 240Hz OLED gaming & creator laptop, 32GB RAM, 1TB NVMe.", 14, 5),
            ("CT-LAP-402", "Lenovo ThinkPad X1 Carbon Gen 12", "Laptops", 82500.00m, "Ultra-light enterprise Ultrabook, Intel Core Ultra 7, 32GB LPDDR5X.", 9, 5),
            ("CT-GPU-4070", "MSI GeForce RTX 4070 SUPER 12GB Gaming X", "Components", 36500.00m, "Dual-fan Ada Lovelace GPU with DLSS 3.5 support.", 3, 8),                // LOW STOCK
            ("CT-CPU-7800X", "AMD Ryzen 7 7800X3D Processor", "Components", 23900.00m, "8-Core 16-Thread 3D V-Cache AM5 desktop processor.", 22, 10),
            ("CT-MON-27Q", "LG UltraGear 27\" QHD 180Hz IPS Monitor", "Monitors", 14200.00m, "1ms Nano IPS WQHD gaming & productivity monitor, HDR400.", 31, 10),
            ("CT-MON-34UW", "Dell UltraSharp 34\" Curved USB-C Hub Monitor", "Monitors", 32800.00m, "WQHD IPS Black curved workstation display with 90W PD.", 11, 5),
            ("CT-SSD-2TB", "Samsung 990 PRO 2TB PCIe 4.0 NVMe SSD", "Storage", 9450.00m, "Up to 7,450 MB/s sequential read M.2 2280 internal SSD.", 48, 15),
            ("CT-RAM-32D5", "Corsair Vengeance RGB 32GB (2x16) DDR5-6000", "Components", 6850.00m, "CL30 AMD EXPO & Intel XMP 3.0 dual-channel memory kit.", 36, 12),
            ("CT-KEY-MX3", "Logitech MX Mechanical Wireless Keyboard", "Peripherals", 7900.00m, "Tactile quiet low-profile backlit multi-device keyboard.", 27, 10),
            ("CT-MOU-MX3S", "Logitech MX Master 3S Wireless Mouse", "Peripherals", 4950.00m, "8K DPI MagSpeed electromagnetic scroll ergonomic mouse.", 44, 15),
            ("CT-AUD-XM5", "Sony WH-1000XM5 Wireless ANC Headphones", "Audio", 17600.00m, "Industry-leading noise cancellation with 30-hour battery life.", 4, 10),         // LOW STOCK
            ("CT-NET-AX55", "TP-Link Archer AX55 Wi-Fi 6 Gigabit Router", "Networking", 3450.00m, "AX3000 dual-band OFDMA wireless router with OneMesh.", 55, 15),
            ("CT-UPS-1500", "APC Smart-UPS 1500VA Line Interactive", "Power", 19200.00m, "Sinewave battery backup & AVR surge protection for workstations.", 16, 6),
            ("CT-DOC-TB4", "Anker 778 Thunderbolt 4 Docking Station", "Accessories", 12900.00m, "12-in-1 100W charging dock supporting dual 4K displays.", 19, 8),
            ("CT-TAB-S9", "Samsung Galaxy Tab S9 Wi-Fi 256GB + S-Pen", "Tablets", 38900.00m, "11-inch Dynamic AMOLED 2X IP68 tablet with Snapdragon 8 Gen 2.", 18, 6)
        ];

        var cairoTechProducts = new List<Product>();
        var cairoTechStocks = new List<BranchStock>();

        for (int i = 0; i < cairoTechSpecs.Length; i++)
        {
            var spec = cairoTechSpecs[i];
            var prod = new Product
            {
                Id = Guid.Parse($"22222222-dddd-0000-0000-{(i + 1):D12}"),
                TenantId = CairoTechTenantId,
                Sku = spec.Sku,
                Name = spec.Name,
                Category = spec.Category,
                UnitPrice = spec.Price,
                Description = spec.Desc
            };
            cairoTechProducts.Add(prod);

            cairoTechStocks.Add(new BranchStock
            {
                TenantId = CairoTechTenantId,
                BranchId = cairoTechWarehouse.Id,
                ProductId = prod.Id,
                QuantityOnHand = spec.Qty,
                ReorderLevel = spec.Reorder
            });
        }

        var cairoTechAgreements = new List<SupplierPriceAgreement>
        {
            new() { TenantId = CairoTechTenantId, SupplierId = cairoTechSupplier.Id, ProductId = cairoTechProducts[2].Id, AgreedUnitPrice = 31500.00m, ValidUntil = now.AddMonths(6) },
            new() { TenantId = CairoTechTenantId, SupplierId = cairoTechSupplier.Id, ProductId = cairoTechProducts[6].Id, AgreedUnitPrice = 7900.00m, ValidUntil = now.AddMonths(6) },
            new() { TenantId = CairoTechTenantId, SupplierId = cairoTechSupplier.Id, ProductId = cairoTechProducts[10].Id, AgreedUnitPrice = 14800.00m, ValidUntil = now.AddMonths(6) }
        };

        // 5 Sample Customer Orders for CairoTech Store
        var cairoTechOrders = new List<Order>
        {
            CreateOrder(CairoTechTenantId, "Youssef Mansour", OrderChannel.Web, OrderStatus.Delivered, now.AddDays(-6),
                (cairoTechProducts[0], 1), (cairoTechProducts[9], 1)),
            CreateOrder(CairoTechTenantId, "Salma Abdelrahman", OrderChannel.WhatsApp, OrderStatus.Shipped, now.AddDays(-4),
                (cairoTechProducts[4], 2), (cairoTechProducts[8], 1)),
            CreateOrder(CairoTechTenantId, "Tarek El-Gendy", OrderChannel.Web, OrderStatus.Processing, now.AddDays(-2),
                (cairoTechProducts[2], 1), (cairoTechProducts[3], 1), (cairoTechProducts[7], 1)),
            CreateOrder(CairoTechTenantId, "Mariam Khaled", OrderChannel.WhatsApp, OrderStatus.Confirmed, now.AddDays(-1),
                (cairoTechProducts[10], 1), (cairoTechProducts[6], 1)),
            CreateOrder(CairoTechTenantId, "Hossam El-Din Studio", OrderChannel.Web, OrderStatus.Pending, now.AddHours(-5),
                (cairoTechProducts[1], 2), (cairoTechProducts[5], 2), (cairoTechProducts[13], 2))
        };

        // ------------------------------------------------------------------
        // 4. Seed Knowledge Documents (Policies, Contracts, Catalogs)
        // ------------------------------------------------------------------
        var knowledgeDocs = new List<KnowledgeDocument>
        {
            new()
            {
                TenantId = DeltaTenantId,
                BranchId = null,
                Title = "Delta B2B Return & Damaged Freight Policy v3.2",
                FileName = "delta-b2b-return-policy-2026.pdf",
                DocumentType = DocumentType.Policy,
                IsIndexed = true,
                UploadedAt = now.AddDays(-20)
            },
            new()
            {
                TenantId = DeltaTenantId,
                BranchId = deltaCairoBranch.Id,
                Title = "Nile Industrial Master Framework Agreement 2026",
                FileName = "nile-industrial-msa-2026.pdf",
                DocumentType = DocumentType.Contract,
                IsIndexed = true,
                UploadedAt = now.AddDays(-14)
            },
            new()
            {
                TenantId = DeltaTenantId,
                BranchId = null,
                Title = "Industrial Automation & Hydraulics Catalog Q4",
                FileName = "delta-industrial-catalog-q4.pdf",
                DocumentType = DocumentType.Catalog,
                IsIndexed = false,
                UploadedAt = now.AddDays(-3)
            },
            new()
            {
                TenantId = CairoTechTenantId,
                BranchId = null,
                Title = "CairoTech 14-Day Consumer Protection & RMA Policy",
                FileName = "cairotech-14day-return-policy.pdf",
                DocumentType = DocumentType.Policy,
                IsIndexed = true,
                UploadedAt = now.AddDays(-18)
            },
            new()
            {
                TenantId = CairoTechTenantId,
                BranchId = cairoTechWarehouse.Id,
                Title = "GPU & Seal-Broken Electronics Inspection SOP",
                FileName = "cairotech-gpu-rma-sop.pdf",
                DocumentType = DocumentType.Policy,
                IsIndexed = true,
                UploadedAt = now.AddDays(-7)
            }
        };

        // ------------------------------------------------------------------
        // 5. Seed Sample PendingAgentActions (Human-in-the-Loop Queue)
        // ------------------------------------------------------------------
        var pendingActions = new List<PendingAgentAction>
        {
            new()
            {
                Id = Guid.Parse("33333333-0000-0000-0000-000000000001"),
                TenantId = DeltaTenantId,
                RequestedByUserId = "copilot-inventory-agent",
                ActionType = AgentActionType.CreatePurchaseOrder,
                PayloadJson = """
                {
                  "supplier": "Mediterranean Electrical Wholesale",
                  "branch": "Cairo Branch",
                  "items": [
                    { "sku": "SKU-1042-PRO", "qty": 25, "agreedUnitPrice": 6400.00 },
                    { "sku": "SKU-1004-PRO", "qty": 40, "agreedUnitPrice": 1480.00 }
                  ],
                  "estimatedTotalEgp": 219200.00,
                  "paymentTermsDays": 60
                }
                """,
                ReasoningSummary = "Detected critical stock depletion in Cairo & Alexandria branches: SKU-1042-PRO (4 units in Cairo vs 20 reorder threshold) and SKU-1004-PRO (6 units in Cairo vs 25 threshold). Proposed replenishment PO uses active contract pricing with Mediterranean Electrical Wholesale.",
                Status = AgentActionStatus.Pending,
                CreatedAt = now.AddHours(-3)
            },
            new()
            {
                Id = Guid.Parse("33333333-0000-0000-0000-000000000002"),
                TenantId = DeltaTenantId,
                RequestedByUserId = "copilot-ap-audit-agent",
                ActionType = AgentActionType.SendDiscrepancyEmail,
                PayloadJson = """
                {
                  "to": "orders@nileindustrial.eg",
                  "invoiceNumber": "INV-NILE-2026-0891",
                  "sku": "SKU-1001-PRO",
                  "billedUnitPrice": 2125.00,
                  "agreedUnitPrice": 1950.00,
                  "totalOverchargeEgp": 3500.00,
                  "requestedAction": "Issue Credit Note CN-0891"
                }
                """,
                ReasoningSummary = "Invoice INV-NILE-2026-0891 billed SKU-1001-PRO at 2,125.00 EGP/unit, exceeding the active Master Supply Agreement rate of 1,950.00 EGP/unit across 20 units (+3,500.00 EGP discrepancy). Holding invoice approval until human manager authorizes supplier dispute notice.",
                Status = AgentActionStatus.Pending,
                CreatedAt = now.AddHours(-1)
            },
            new()
            {
                Id = Guid.Parse("33333333-0000-0000-0000-000000000003"),
                TenantId = CairoTechTenantId,
                RequestedByUserId = "copilot-rma-agent",
                ActionType = AgentActionType.ApproveReturn,
                PayloadJson = """
                {
                  "customer": "Mariam Khaled",
                  "sku": "CT-AUD-XM5",
                  "daysSincePurchase": 5,
                  "factorySealIntact": true,
                  "refundAmountEgp": 17600.00
                }
                """,
                ReasoningSummary = "Customer requested return 5 days post-delivery (within CairoTech 14-day return window) with unopened factory seal verified. Recommend RMA approval for full refund.",
                Status = AgentActionStatus.Pending,
                CreatedAt = now.AddHours(-2)
            },
            new()
            {
                Id = Guid.Parse("33333333-0000-0000-0000-000000000004"),
                TenantId = CairoTechTenantId,
                RequestedByUserId = "copilot-inventory-agent",
                ActionType = AgentActionType.CreatePurchaseOrder,
                PayloadJson = """
                {
                  "supplier": "MENA Tech Authorized Distributors",
                  "items": [
                    { "sku": "CT-GPU-4070", "qty": 10, "agreedUnitPrice": 31500.00 },
                    { "sku": "CT-AUD-XM5", "qty": 12, "agreedUnitPrice": 14800.00 }
                  ],
                  "estimatedTotalEgp": 492600.00
                }
                """,
                ReasoningSummary = "RTX 4070 SUPER (3 left vs reorder 8) and Sony WH-1000XM5 (4 left vs reorder 10) fell below warehouse safety stock ahead of weekend campaign.",
                Status = AgentActionStatus.Pending,
                CreatedAt = now.AddMinutes(-40)
            }
        };

        // ------------------------------------------------------------------
        // 6. Seed Sample AiAuditLogs (Phase 4 AI Ops & ROI Telemetry)
        // ------------------------------------------------------------------
        var auditLogs = new List<AiAuditLog>
        {
            // 5 entries for Delta Trading
            new() { TenantId = DeltaTenantId, UserId = "admin@commercecore.ai", FeatureName = "InvoiceVisionExtraction", ModelName = "gpt-4o-mini (sample-seed)", InputTokens = 1840, OutputTokens = 410, EstimatedCostUsd = 0.000522m, LatencyMs = 1420, IsCacheHit = false, CreatedAt = now.AddHours(-9) },
            new() { TenantId = DeltaTenantId, UserId = "manager@commercecore.ai", FeatureName = "PolicyHybridRag", ModelName = "text-embedding-3-small + gpt-4o-mini", InputTokens = 2310, OutputTokens = 320, EstimatedCostUsd = 0.000538m, LatencyMs = 890, IsCacheHit = false, CreatedAt = now.AddHours(-6) },
            new() { TenantId = DeltaTenantId, UserId = "manager@commercecore.ai", FeatureName = "PolicyHybridRag", ModelName = "semantic-cache", InputTokens = 0, OutputTokens = 0, EstimatedCostUsd = 0.000000m, LatencyMs = 38, IsCacheHit = true, CreatedAt = now.AddHours(-5) },
            new() { TenantId = DeltaTenantId, UserId = "admin@commercecore.ai", FeatureName = "OperationsAgentReplenish", ModelName = "gpt-4o (sample-seed)", InputTokens = 3120, OutputTokens = 640, EstimatedCostUsd = 0.014200m, LatencyMs = 2180, IsCacheHit = false, CreatedAt = now.AddHours(-3) },
            new() { TenantId = DeltaTenantId, UserId = "cashier@commercecore.ai", FeatureName = "WhatsAppOrderParser", ModelName = "gpt-4o-mini (sample-seed)", InputTokens = 620, OutputTokens = 195, EstimatedCostUsd = 0.000210m, LatencyMs = 640, IsCacheHit = false, CreatedAt = now.AddHours(-1) },

            // 5 entries for CairoTech Store
            new() { TenantId = CairoTechTenantId, UserId = "cashier@commercecore.ai", FeatureName = "WhatsAppOrderParser", ModelName = "gpt-4o-mini (sample-seed)", InputTokens = 540, OutputTokens = 180, EstimatedCostUsd = 0.000189m, LatencyMs = 580, IsCacheHit = false, CreatedAt = now.AddHours(-8) },
            new() { TenantId = CairoTechTenantId, UserId = "cashier@commercecore.ai", FeatureName = "PolicyHybridRag", ModelName = "semantic-cache", InputTokens = 0, OutputTokens = 0, EstimatedCostUsd = 0.000000m, LatencyMs = 29, IsCacheHit = true, CreatedAt = now.AddHours(-6) },
            new() { TenantId = CairoTechTenantId, UserId = "manager@commercecore.ai", FeatureName = "RmaEligibilityAgent", ModelName = "gpt-4o-mini (sample-seed)", InputTokens = 1490, OutputTokens = 290, EstimatedCostUsd = 0.000398m, LatencyMs = 1110, IsCacheHit = false, CreatedAt = now.AddHours(-4) },
            new() { TenantId = CairoTechTenantId, UserId = "admin@commercecore.ai", FeatureName = "PolicyHybridRag", ModelName = "semantic-cache", InputTokens = 0, OutputTokens = 0, EstimatedCostUsd = 0.000000m, LatencyMs = 34, IsCacheHit = true, CreatedAt = now.AddHours(-2) },
            new() { TenantId = CairoTechTenantId, UserId = "admin@commercecore.ai", FeatureName = "OperationsAgentReplenish", ModelName = "gpt-4o (sample-seed)", InputTokens = 2850, OutputTokens = 520, EstimatedCostUsd = 0.012325m, LatencyMs = 1950, IsCacheHit = false, CreatedAt = now.AddMinutes(-45) }
        };

        await db.Tenants.AddRangeAsync([deltaTenant, cairoTechTenant], ct);
        await db.Branches.AddRangeAsync([deltaCairoBranch, deltaAlexBranch, cairoTechWarehouse], ct);
        await db.Suppliers.AddRangeAsync([.. deltaSuppliers, cairoTechSupplier], ct);
        await db.Products.AddRangeAsync([.. deltaProducts, .. cairoTechProducts], ct);
        await db.BranchStocks.AddRangeAsync([.. deltaStocks, .. cairoTechStocks], ct);
        await db.SupplierPriceAgreements.AddRangeAsync([.. deltaAgreements, .. cairoTechAgreements], ct);
        await db.SupplierInvoices.AddAsync(sampleDeltaInvoice, ct);
        await db.Orders.AddRangeAsync([.. deltaOrders, .. cairoTechOrders], ct);
        await db.KnowledgeDocuments.AddRangeAsync(knowledgeDocs, ct);
        await db.PendingAgentActions.AddRangeAsync(pendingActions, ct);
        await db.AiAuditLogs.AddRangeAsync(auditLogs, ct);

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Database seeding completed: 2 tenants, 30 products, 3 demo users, HITL actions, and AI audit logs.");
    }

    private static Order CreateOrder(
        Guid tenantId,
        string customerName,
        OrderChannel channel,
        OrderStatus status,
        DateTime createdAt,
        params (Product Product, int Quantity)[] lines)
    {
        var items = lines.Select(l =>
        {
            var lineTotal = decimal.Round(l.Product.UnitPrice * l.Quantity, 2);
            return new OrderItem
            {
                TenantId = tenantId,
                ProductId = l.Product.Id,
                Sku = l.Product.Sku,
                ProductName = l.Product.Name,
                Quantity = l.Quantity,
                UnitPrice = l.Product.UnitPrice,
                LineTotal = lineTotal
            };
        }).ToList();

        return new Order
        {
            TenantId = tenantId,
            CustomerName = customerName,
            Channel = channel,
            Status = status,
            TotalAmount = items.Sum(i => i.LineTotal),
            CreatedAt = createdAt,
            Items = items
        };
    }
}
