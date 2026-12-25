using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261008181500_AddNetworkSubscriptionCutoffMinutes")]
public partial class AddNetworkSubscriptionCutoffMinutes : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.Networks', N'SubscriptionCutoffMinutes') IS NULL
            BEGIN
                ALTER TABLE [dbo].[Networks]
                    ADD [SubscriptionCutoffMinutes] int NOT NULL
                        CONSTRAINT [DF_Networks_SubscriptionCutoffMinutes] DEFAULT (1439);
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.Networks', N'SubscriptionCutoffMinutes') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[Networks] DROP CONSTRAINT [DF_Networks_SubscriptionCutoffMinutes];
                ALTER TABLE [dbo].[Networks] DROP COLUMN [SubscriptionCutoffMinutes];
            END
            """);
    }
}
