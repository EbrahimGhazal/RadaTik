using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations
{
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20261120190000_AddPriceOfferJoinFinanceIntegrity")]
    public partial class AddPriceOfferJoinFinanceIntegrity : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Separate batches so SQL Server does not compile UPDATE against a column
            // that is only added earlier in the same batch.
            migrationBuilder.Sql(
                """
                IF COL_LENGTH(N'dbo.CompanyPriceOfferAcknowledgements', N'JoinFinanceStatus') IS NULL
                    ALTER TABLE [dbo].[CompanyPriceOfferAcknowledgements]
                        ADD [JoinFinanceStatus] tinyint NOT NULL
                        CONSTRAINT [DF_CompanyPriceOfferAcknowledgements_JoinFinanceStatus] DEFAULT (0);
                """);

            migrationBuilder.Sql(
                """
                IF COL_LENGTH(N'dbo.CompanyPriceOfferAcknowledgements', N'QuotedAmountDue') IS NULL
                    ALTER TABLE [dbo].[CompanyPriceOfferAcknowledgements] ADD [QuotedAmountDue] decimal(18,2) NULL;
                """);

            migrationBuilder.Sql(
                """
                IF COL_LENGTH(N'dbo.CompanyPriceOfferAcknowledgements', N'QuotedCurrency') IS NULL
                    ALTER TABLE [dbo].[CompanyPriceOfferAcknowledgements] ADD [QuotedCurrency] int NULL;
                """);

            migrationBuilder.Sql(
                """
                IF COL_LENGTH(N'dbo.CompanyPriceOfferAcknowledgements', N'QuotedAtUtc') IS NULL
                    ALTER TABLE [dbo].[CompanyPriceOfferAcknowledgements] ADD [QuotedAtUtc] datetime2 NULL;
                """);

            migrationBuilder.Sql(
                """
                IF COL_LENGTH(N'dbo.CompanyPriceOfferAcknowledgements', N'ActivationAttemptCount') IS NULL
                    ALTER TABLE [dbo].[CompanyPriceOfferAcknowledgements]
                        ADD [ActivationAttemptCount] int NOT NULL
                        CONSTRAINT [DF_CompanyPriceOfferAcknowledgements_ActivationAttemptCount] DEFAULT (0);
                """);

            migrationBuilder.Sql(
                """
                IF COL_LENGTH(N'dbo.CompanyPriceOfferAcknowledgements', N'LastActivationAttemptUtc') IS NULL
                    ALTER TABLE [dbo].[CompanyPriceOfferAcknowledgements] ADD [LastActivationAttemptUtc] datetime2 NULL;
                """);

            migrationBuilder.Sql(
                """
                IF COL_LENGTH(N'dbo.CompanyPriceOfferAcknowledgements', N'LastActivationError') IS NULL
                    ALTER TABLE [dbo].[CompanyPriceOfferAcknowledgements] ADD [LastActivationError] nvarchar(500) NULL;
                """);

            migrationBuilder.Sql(
                """
                UPDATE [dbo].[CompanyPriceOfferAcknowledgements]
                SET [JoinFinanceStatus] = 3
                WHERE [JoinedAtUtc] IS NOT NULL AND ISNULL([JoinFinanceStatus], 0) = 0;

                UPDATE [dbo].[CompanyPriceOfferAcknowledgements]
                SET [JoinFinanceStatus] = 1
                WHERE [JoinedAtUtc] IS NULL AND [JoinScheduledAtUtc] IS NOT NULL AND ISNULL([JoinFinanceStatus], 0) = 0;
                """);

            migrationBuilder.Sql(
                """
                IF NOT EXISTS (
                    SELECT 1 FROM sys.indexes
                    WHERE name = N'IX_CompanyPriceOfferAcknowledgements_Finance'
                      AND object_id = OBJECT_ID(N'dbo.CompanyPriceOfferAcknowledgements'))
                BEGIN
                    CREATE INDEX [IX_CompanyPriceOfferAcknowledgements_Finance]
                        ON [dbo].[CompanyPriceOfferAcknowledgements] ([JoinFinanceStatus], [ScheduledActivateOn], [JoinedAtUtc]);
                END
                """);

            migrationBuilder.Sql(
                """
                IF NOT EXISTS (
                    SELECT 1 FROM sys.indexes
                    WHERE name = N'IX_CompanyPriceOfferAcknowledgements_JoinPaymentReference'
                      AND object_id = OBJECT_ID(N'dbo.CompanyPriceOfferAcknowledgements'))
                BEGIN
                    CREATE INDEX [IX_CompanyPriceOfferAcknowledgements_JoinPaymentReference]
                        ON [dbo].[CompanyPriceOfferAcknowledgements] ([JoinPaymentReference]);
                END
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                IF EXISTS (
                    SELECT 1 FROM sys.indexes
                    WHERE name = N'IX_CompanyPriceOfferAcknowledgements_JoinPaymentReference'
                      AND object_id = OBJECT_ID(N'dbo.CompanyPriceOfferAcknowledgements'))
                    DROP INDEX [IX_CompanyPriceOfferAcknowledgements_JoinPaymentReference]
                        ON [dbo].[CompanyPriceOfferAcknowledgements];
                """);

            migrationBuilder.Sql(
                """
                IF EXISTS (
                    SELECT 1 FROM sys.indexes
                    WHERE name = N'IX_CompanyPriceOfferAcknowledgements_Finance'
                      AND object_id = OBJECT_ID(N'dbo.CompanyPriceOfferAcknowledgements'))
                    DROP INDEX [IX_CompanyPriceOfferAcknowledgements_Finance]
                        ON [dbo].[CompanyPriceOfferAcknowledgements];
                """);

            migrationBuilder.Sql(
                """
                IF COL_LENGTH(N'dbo.CompanyPriceOfferAcknowledgements', N'LastActivationError') IS NOT NULL
                    ALTER TABLE [dbo].[CompanyPriceOfferAcknowledgements] DROP COLUMN [LastActivationError];
                """);
            migrationBuilder.Sql(
                """
                IF COL_LENGTH(N'dbo.CompanyPriceOfferAcknowledgements', N'LastActivationAttemptUtc') IS NOT NULL
                    ALTER TABLE [dbo].[CompanyPriceOfferAcknowledgements] DROP COLUMN [LastActivationAttemptUtc];
                """);
            migrationBuilder.Sql(
                """
                IF COL_LENGTH(N'dbo.CompanyPriceOfferAcknowledgements', N'ActivationAttemptCount') IS NOT NULL
                BEGIN
                    DECLARE @df1 sysname;
                    SELECT @df1 = dc.name
                    FROM sys.default_constraints dc
                    INNER JOIN sys.columns c ON c.default_object_id = dc.object_id
                    WHERE dc.parent_object_id = OBJECT_ID(N'dbo.CompanyPriceOfferAcknowledgements')
                      AND c.name = N'ActivationAttemptCount';
                    IF @df1 IS NOT NULL EXEC(N'ALTER TABLE [dbo].[CompanyPriceOfferAcknowledgements] DROP CONSTRAINT [' + @df1 + N']');
                    ALTER TABLE [dbo].[CompanyPriceOfferAcknowledgements] DROP COLUMN [ActivationAttemptCount];
                END
                """);
            migrationBuilder.Sql(
                """
                IF COL_LENGTH(N'dbo.CompanyPriceOfferAcknowledgements', N'QuotedAtUtc') IS NOT NULL
                    ALTER TABLE [dbo].[CompanyPriceOfferAcknowledgements] DROP COLUMN [QuotedAtUtc];
                """);
            migrationBuilder.Sql(
                """
                IF COL_LENGTH(N'dbo.CompanyPriceOfferAcknowledgements', N'QuotedCurrency') IS NOT NULL
                    ALTER TABLE [dbo].[CompanyPriceOfferAcknowledgements] DROP COLUMN [QuotedCurrency];
                """);
            migrationBuilder.Sql(
                """
                IF COL_LENGTH(N'dbo.CompanyPriceOfferAcknowledgements', N'QuotedAmountDue') IS NOT NULL
                    ALTER TABLE [dbo].[CompanyPriceOfferAcknowledgements] DROP COLUMN [QuotedAmountDue];
                """);
            migrationBuilder.Sql(
                """
                IF COL_LENGTH(N'dbo.CompanyPriceOfferAcknowledgements', N'JoinFinanceStatus') IS NOT NULL
                BEGIN
                    DECLARE @df sysname;
                    SELECT @df = dc.name
                    FROM sys.default_constraints dc
                    INNER JOIN sys.columns c ON c.default_object_id = dc.object_id
                    WHERE dc.parent_object_id = OBJECT_ID(N'dbo.CompanyPriceOfferAcknowledgements')
                      AND c.name = N'JoinFinanceStatus';
                    IF @df IS NOT NULL EXEC(N'ALTER TABLE [dbo].[CompanyPriceOfferAcknowledgements] DROP CONSTRAINT [' + @df + N']');
                    ALTER TABLE [dbo].[CompanyPriceOfferAcknowledgements] DROP COLUMN [JoinFinanceStatus];
                END
                """);
        }
    }
}
