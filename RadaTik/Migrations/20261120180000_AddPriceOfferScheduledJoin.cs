using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations
{
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20261120180000_AddPriceOfferScheduledJoin")]
    public partial class AddPriceOfferScheduledJoin : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                IF COL_LENGTH(N'dbo.CompanyPriceOfferAcknowledgements', N'JoinScheduledAtUtc') IS NULL
                    ALTER TABLE [dbo].[CompanyPriceOfferAcknowledgements] ADD [JoinScheduledAtUtc] datetime2 NULL;

                IF COL_LENGTH(N'dbo.CompanyPriceOfferAcknowledgements', N'ScheduledActivateOn') IS NULL
                    ALTER TABLE [dbo].[CompanyPriceOfferAcknowledgements] ADD [ScheduledActivateOn] datetime2 NULL;

                IF NOT EXISTS (
                    SELECT 1 FROM sys.indexes
                    WHERE name = N'IX_CompanyPriceOfferAcknowledgements_Scheduled'
                      AND object_id = OBJECT_ID(N'dbo.CompanyPriceOfferAcknowledgements'))
                BEGIN
                    CREATE INDEX [IX_CompanyPriceOfferAcknowledgements_Scheduled]
                        ON [dbo].[CompanyPriceOfferAcknowledgements] ([JoinedAtUtc], [JoinScheduledAtUtc], [ScheduledActivateOn]);
                END
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                IF EXISTS (
                    SELECT 1 FROM sys.indexes
                    WHERE name = N'IX_CompanyPriceOfferAcknowledgements_Scheduled'
                      AND object_id = OBJECT_ID(N'dbo.CompanyPriceOfferAcknowledgements'))
                    DROP INDEX [IX_CompanyPriceOfferAcknowledgements_Scheduled] ON [dbo].[CompanyPriceOfferAcknowledgements];

                IF COL_LENGTH(N'dbo.CompanyPriceOfferAcknowledgements', N'ScheduledActivateOn') IS NOT NULL
                    ALTER TABLE [dbo].[CompanyPriceOfferAcknowledgements] DROP COLUMN [ScheduledActivateOn];

                IF COL_LENGTH(N'dbo.CompanyPriceOfferAcknowledgements', N'JoinScheduledAtUtc') IS NOT NULL
                    ALTER TABLE [dbo].[CompanyPriceOfferAcknowledgements] DROP COLUMN [JoinScheduledAtUtc];
                """);
        }
    }
}
