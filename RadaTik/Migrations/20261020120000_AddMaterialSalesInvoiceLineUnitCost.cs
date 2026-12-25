using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261020120000_AddMaterialSalesInvoiceLineUnitCost")]
public partial class AddMaterialSalesInvoiceLineUnitCost : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.MaterialSalesInvoiceLines', N'UnitCost') IS NULL
            BEGIN
                ALTER TABLE [dbo].[MaterialSalesInvoiceLines]
                    ADD [UnitCost] decimal(18,2) NOT NULL
                        CONSTRAINT [DF_MaterialSalesInvoiceLines_UnitCost] DEFAULT (0);
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.MaterialSalesInvoiceLines', N'UnitCost') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[MaterialSalesInvoiceLines] DROP CONSTRAINT [DF_MaterialSalesInvoiceLines_UnitCost];
                ALTER TABLE [dbo].[MaterialSalesInvoiceLines] DROP COLUMN [UnitCost];
            END
            """);
    }
}
