using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261223190000_HardenTenantIsolationAndSecrets")]
public partial class HardenTenantIsolationAndSecrets : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // ALTER must be its own batch: SQL Server compiles the whole batch and rejects
        // references to a column added earlier in the same batch.
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.JoinRequests', N'NetworkId') IS NULL
            BEGIN
                ALTER TABLE [dbo].[JoinRequests] ADD [NetworkId] int NULL;
            END
            """);

        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.JoinRequests', N'NetworkId') IS NOT NULL
               AND NOT EXISTS (
                    SELECT 1 FROM sys.indexes
                    WHERE name = N'IX_JoinRequests_NetworkId'
                      AND object_id = OBJECT_ID(N'dbo.JoinRequests'))
            BEGIN
                CREATE INDEX [IX_JoinRequests_NetworkId] ON [dbo].[JoinRequests] ([NetworkId]);
            END
            """);

        migrationBuilder.Sql(
            """
            UPDATE jr
            SET jr.NetworkId = p.NetworkId
            FROM [dbo].[JoinRequests] jr
            INNER JOIN [dbo].[Profiles] p ON p.Id = jr.RequestedProfileId
            WHERE jr.NetworkId IS NULL AND p.NetworkId IS NOT NULL;
            """);

        migrationBuilder.Sql(
            """
            UPDATE jr
            SET jr.NetworkId = NULL
            FROM [dbo].[JoinRequests] jr
            LEFT JOIN [dbo].[Networks] n ON n.Id = jr.NetworkId
            WHERE jr.NetworkId IS NOT NULL AND n.Id IS NULL;

            IF COL_LENGTH(N'dbo.JoinRequests', N'NetworkId') IS NOT NULL
               AND NOT EXISTS (
                    SELECT 1 FROM sys.foreign_keys
                    WHERE name = N'FK_JoinRequests_Networks_NetworkId')
            BEGIN
                ALTER TABLE [dbo].[JoinRequests] WITH CHECK
                    ADD CONSTRAINT [FK_JoinRequests_Networks_NetworkId]
                    FOREIGN KEY ([NetworkId]) REFERENCES [dbo].[Networks] ([Id]);
            END
            """);

        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.PasswordResetRequests', N'VerificationCode') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[PasswordResetRequests] ALTER COLUMN [VerificationCode] nvarchar(64) NULL;
            END
            """);

        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.NetworkCustomerServiceSettings', N'AiApiKey') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[NetworkCustomerServiceSettings] ALTER COLUMN [AiApiKey] nvarchar(1024) NULL;
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_JoinRequests_Networks_NetworkId')
                ALTER TABLE [dbo].[JoinRequests] DROP CONSTRAINT [FK_JoinRequests_Networks_NetworkId];

            IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_JoinRequests_NetworkId' AND object_id = OBJECT_ID(N'dbo.JoinRequests'))
                DROP INDEX [IX_JoinRequests_NetworkId] ON [dbo].[JoinRequests];

            IF COL_LENGTH(N'dbo.JoinRequests', N'NetworkId') IS NOT NULL
                ALTER TABLE [dbo].[JoinRequests] DROP COLUMN [NetworkId];
            """);
    }
}
