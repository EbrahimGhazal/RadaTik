using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261207190000_AddClientPaymentIntentBillableMonths")]
public partial class AddClientPaymentIntentBillableMonths : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.ClientPaymentIntents', N'BillableMonths') IS NULL
            BEGIN
                ALTER TABLE [dbo].[ClientPaymentIntents]
                    ADD [BillableMonths] int NULL;
            END

            IF COL_LENGTH(N'dbo.ClientPaymentIntents', N'CyclePrice') IS NULL
            BEGIN
                ALTER TABLE [dbo].[ClientPaymentIntents]
                    ADD [CyclePrice] decimal(18,2) NULL;
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.ClientPaymentIntents', N'CyclePrice') IS NOT NULL
                ALTER TABLE [dbo].[ClientPaymentIntents] DROP COLUMN [CyclePrice];

            IF COL_LENGTH(N'dbo.ClientPaymentIntents', N'BillableMonths') IS NOT NULL
                ALTER TABLE [dbo].[ClientPaymentIntents] DROP COLUMN [BillableMonths];
            """);
    }
}
