using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CommerceCore.Infrastructure.Data.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddUniqueSupplierInvoiceIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
                UPDATE [SupplierInvoices]
                SET [InvoiceNumber] = UPPER(LTRIM(RTRIM([InvoiceNumber])))
                WHERE [InvoiceNumber] IS NOT NULL
                  AND [InvoiceNumber] <> UPPER(LTRIM(RTRIM([InvoiceNumber])));

                ;WITH RankedDuplicates AS (
                    SELECT
                        [Id],
                        ROW_NUMBER() OVER (
                            PARTITION BY [TenantId], [SupplierId], [InvoiceNumber]
                            ORDER BY [CreatedAt] ASC, [Id] ASC
                        ) AS RowNum
                    FROM [SupplierInvoices]
                    WHERE [InvoiceNumber] IS NOT NULL
                      AND [InvoiceNumber] <> N''
                      AND [InvoiceNumber] <> N'UNKNOWN'
                )
                DELETE items
                FROM [SupplierInvoiceItems] AS items
                INNER JOIN RankedDuplicates AS dup ON items.[SupplierInvoiceId] = dup.[Id]
                WHERE dup.RowNum > 1;

                ;WITH RankedDuplicates AS (
                    SELECT
                        [Id],
                        ROW_NUMBER() OVER (
                            PARTITION BY [TenantId], [SupplierId], [InvoiceNumber]
                            ORDER BY [CreatedAt] ASC, [Id] ASC
                        ) AS RowNum
                    FROM [SupplierInvoices]
                    WHERE [InvoiceNumber] IS NOT NULL
                      AND [InvoiceNumber] <> N''
                      AND [InvoiceNumber] <> N'UNKNOWN'
                )
                DELETE inv
                FROM [SupplierInvoices] AS inv
                INNER JOIN RankedDuplicates AS dup ON inv.[Id] = dup.[Id]
                WHERE dup.RowNum > 1;
            ");

            migrationBuilder.CreateIndex(
                name: "IX_SupplierInvoices_TenantId_SupplierId_InvoiceNumber",
                table: "SupplierInvoices",
                columns: new[] { "TenantId", "SupplierId", "InvoiceNumber" },
                unique: true,
                filter: "[InvoiceNumber] IS NOT NULL AND [InvoiceNumber] <> N'' AND [InvoiceNumber] <> N'UNKNOWN'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SupplierInvoices_TenantId_SupplierId_InvoiceNumber",
                table: "SupplierInvoices");
        }
    }
}
