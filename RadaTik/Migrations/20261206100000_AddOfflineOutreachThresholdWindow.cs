using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261206100000_AddOfflineOutreachThresholdWindow")]
public partial class AddOfflineOutreachThresholdWindow : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.NetworkCustomerServiceSettings', N'OfflineThresholdValue') IS NULL
            BEGIN
                ALTER TABLE [dbo].[NetworkCustomerServiceSettings]
                    ADD [OfflineThresholdValue] int NOT NULL
                        CONSTRAINT [DF_CsSet_OffVal] DEFAULT (24);
            END

            IF COL_LENGTH(N'dbo.NetworkCustomerServiceSettings', N'OfflineThresholdUnit') IS NULL
            BEGIN
                ALTER TABLE [dbo].[NetworkCustomerServiceSettings]
                    ADD [OfflineThresholdUnit] tinyint NOT NULL
                        CONSTRAINT [DF_CsSet_OffUnit] DEFAULT (0);
            END

            IF COL_LENGTH(N'dbo.NetworkCustomerServiceSettings', N'OfflineOutreachStartLocal') IS NULL
            BEGIN
                ALTER TABLE [dbo].[NetworkCustomerServiceSettings]
                    ADD [OfflineOutreachStartLocal] int NOT NULL
                        CONSTRAINT [DF_CsSet_OffStart] DEFAULT (9);
            END

            IF COL_LENGTH(N'dbo.NetworkCustomerServiceSettings', N'OfflineOutreachEndLocal') IS NULL
            BEGIN
                ALTER TABLE [dbo].[NetworkCustomerServiceSettings]
                    ADD [OfflineOutreachEndLocal] int NOT NULL
                        CONSTRAINT [DF_CsSet_OffEnd] DEFAULT (21);
            END

            -- ترحيل عبر SQL ديناميكي حتى لا يفشل التحليل قبل وجود الأعمدة في نفس الدفعة
            EXEC(N'
            UPDATE [dbo].[NetworkCustomerServiceSettings]
            SET
                [OfflineThresholdValue] = CASE
                    WHEN [OfflineThresholdDays] < 1 THEN 1
                    WHEN [OfflineThresholdDays] > 720 THEN 720
                    ELSE [OfflineThresholdDays]
                END,
                [OfflineThresholdUnit] = 1
            WHERE COL_LENGTH(N''dbo.NetworkCustomerServiceSettings'', N''OfflineThresholdValue'') IS NOT NULL;
            ');
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.NetworkCustomerServiceSettings', N'OfflineThresholdValue') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[NetworkCustomerServiceSettings] DROP CONSTRAINT [DF_CsSet_OffVal];
                ALTER TABLE [dbo].[NetworkCustomerServiceSettings] DROP COLUMN [OfflineThresholdValue];
            END
            IF COL_LENGTH(N'dbo.NetworkCustomerServiceSettings', N'OfflineThresholdUnit') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[NetworkCustomerServiceSettings] DROP CONSTRAINT [DF_CsSet_OffUnit];
                ALTER TABLE [dbo].[NetworkCustomerServiceSettings] DROP COLUMN [OfflineThresholdUnit];
            END
            IF COL_LENGTH(N'dbo.NetworkCustomerServiceSettings', N'OfflineOutreachStartLocal') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[NetworkCustomerServiceSettings] DROP CONSTRAINT [DF_CsSet_OffStart];
                ALTER TABLE [dbo].[NetworkCustomerServiceSettings] DROP COLUMN [OfflineOutreachStartLocal];
            END
            IF COL_LENGTH(N'dbo.NetworkCustomerServiceSettings', N'OfflineOutreachEndLocal') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[NetworkCustomerServiceSettings] DROP CONSTRAINT [DF_CsSet_OffEnd];
                ALTER TABLE [dbo].[NetworkCustomerServiceSettings] DROP COLUMN [OfflineOutreachEndLocal];
            END
            """);
    }
}
