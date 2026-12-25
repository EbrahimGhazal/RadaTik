using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261030120000_CompanyZakatDualCurrencyAndDiaryVoid")]
public partial class CompanyZakatDualCurrencyAndDiaryVoid : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // SQL Server يترجم الدفعة كلها قبل التنفيذ، لذلك إضافة العمود والإشارة إليه لا تكونان في أمر واحد.
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.CompanyZakatPolicies', N'EnabledSyp') IS NULL
                ALTER TABLE [dbo].[CompanyZakatPolicies] ADD [EnabledSyp] bit NOT NULL
                    CONSTRAINT [DF_CompanyZakatPolicies_EnabledSyp_mig] DEFAULT (0);
            """);
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.CompanyZakatPolicies', N'EnabledUsd') IS NULL
                ALTER TABLE [dbo].[CompanyZakatPolicies] ADD [EnabledUsd] bit NOT NULL
                    CONSTRAINT [DF_CompanyZakatPolicies_EnabledUsd_mig] DEFAULT (0);
            """);
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.CompanyZakatPolicies', N'AmountOrRateSyp') IS NULL
                ALTER TABLE [dbo].[CompanyZakatPolicies] ADD [AmountOrRateSyp] decimal(18,4) NOT NULL
                    CONSTRAINT [DF_CompanyZakatPolicies_AmountOrRateSyp_mig] DEFAULT (0);
            """);
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.CompanyZakatPolicies', N'AmountOrRateUsd') IS NULL
                ALTER TABLE [dbo].[CompanyZakatPolicies] ADD [AmountOrRateUsd] decimal(18,4) NOT NULL
                    CONSTRAINT [DF_CompanyZakatPolicies_AmountOrRateUsd_mig] DEFAULT (0);
            """);
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.MoneyDiaryEntries', N'IsVoided') IS NULL
                ALTER TABLE [dbo].[MoneyDiaryEntries] ADD [IsVoided] bit NOT NULL
                    CONSTRAINT [DF_MoneyDiaryEntries_IsVoided_mig] DEFAULT (0);
            """);
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.MoneyDiaryEntries', N'VoidedAtUtc') IS NULL
                ALTER TABLE [dbo].[MoneyDiaryEntries] ADD [VoidedAtUtc] datetime2 NULL;
            """);
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.MoneyDiaryEntries', N'VoidedByUserId') IS NULL
                ALTER TABLE [dbo].[MoneyDiaryEntries] ADD [VoidedByUserId] nvarchar(450) NULL;
            """);
        migrationBuilder.Sql(
            """
            -- ترحيل صفوف الزكاة القديمة إلى الأعمدة المزدوجة
            UPDATE [dbo].[CompanyZakatPolicies]
            SET
                [EnabledSyp] = CASE WHEN [Enabled] = 1 AND [Currency] <> 2 THEN 1 ELSE [EnabledSyp] END,
                [EnabledUsd] = CASE WHEN [Enabled] = 1 AND [Currency] = 2 THEN 1 ELSE [EnabledUsd] END,
                [AmountOrRateSyp] = CASE
                    WHEN [Enabled] = 1 AND [Currency] <> 2 AND [AmountOrRateSyp] = 0 THEN [AmountOrRate]
                    ELSE [AmountOrRateSyp] END,
                [AmountOrRateUsd] = CASE
                    WHEN [Enabled] = 1 AND [Currency] = 2 AND [AmountOrRateUsd] = 0 THEN [AmountOrRate]
                    ELSE [AmountOrRateUsd] END
            WHERE [Enabled] = 1 AND [EnabledSyp] = 0 AND [EnabledUsd] = 0;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // لا إسقاط أعمدة مستخدمة — إبقاء التوافق الأمامي.
    }
}
