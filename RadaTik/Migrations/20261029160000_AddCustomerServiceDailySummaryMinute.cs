using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261029160000_AddCustomerServiceDailySummaryMinute")]
public partial class AddCustomerServiceDailySummaryMinute : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.NetworkCustomerServiceSettings', N'DailySummaryMinuteLocal') IS NULL
            BEGIN
                ALTER TABLE [dbo].[NetworkCustomerServiceSettings]
                    ADD [DailySummaryMinuteLocal] int NOT NULL
                        CONSTRAINT [DF_CsSet_Minute] DEFAULT (0);
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.NetworkCustomerServiceSettings', N'DailySummaryMinuteLocal') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[NetworkCustomerServiceSettings]
                    DROP CONSTRAINT [DF_CsSet_Minute];
                ALTER TABLE [dbo].[NetworkCustomerServiceSettings]
                    DROP COLUMN [DailySummaryMinuteLocal];
            END
            """);
    }
}
