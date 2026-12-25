using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RadaTik.Data;

#nullable disable

namespace RadaTik.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261208140000_AddPaymentTransactionCommissionAmount")]
public partial class AddPaymentTransactionCommissionAmount : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // ALTER must be its own batch: SQL Server compiles the whole batch and rejects
        // references to a column added earlier in the same batch.
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.PaymentTransactions', N'CommissionAmount') IS NULL
            BEGIN
                ALTER TABLE [dbo].[PaymentTransactions]
                    ADD [CommissionAmount] decimal(18,2) NOT NULL
                        CONSTRAINT [DF_PaymentTransactions_CommissionAmount] DEFAULT (0);
            END
            """);

        migrationBuilder.Sql(
            """
            -- 1) من سجل محفظة الشركة (إن بقي)
            UPDATE pt
            SET pt.CommissionAmount = src.Fee
            FROM [dbo].[PaymentTransactions] pt
            INNER JOIN (
                SELECT
                    RelatedPaymentTransactionId AS PaymentId,
                    SUM(CASE WHEN SignedAmount < 0 THEN -SignedAmount ELSE SignedAmount END) AS Fee
                FROM [dbo].[NetworkWalletTransactions]
                WHERE [Type] = 5 -- CollectionCommission
                  AND RelatedPaymentTransactionId IS NOT NULL
                GROUP BY RelatedPaymentTransactionId
            ) src ON src.PaymentId = pt.Id
            WHERE pt.CommissionAmount = 0
              AND src.Fee > 0;

            -- 2) من القيود المحاسبية لعمولة التحصيل (SourceType = 7)
            UPDATE pt
            SET pt.CommissionAmount = src.Fee
            FROM [dbo].[PaymentTransactions] pt
            INNER JOIN (
                SELECT
                    je.SourceId AS PaymentId,
                    SUM(jel.Debit) AS Fee
                FROM [dbo].[JournalEntries] je
                INNER JOIN [dbo].[JournalEntryLines] jel ON jel.JournalEntryId = je.Id
                WHERE je.SourceType = 7 -- CollectionCommission
                  AND je.SourceId IS NOT NULL
                  AND jel.Debit > 0
                GROUP BY je.SourceId
            ) src ON src.PaymentId = pt.Id
            WHERE pt.CommissionAmount = 0
              AND src.Fee > 0;

            -- 3) إعادة بناء تاريخية 1% قبل تصفير محافظ التجربة (إن لم يبقَ مصدر)
            UPDATE [dbo].[PaymentTransactions]
            SET CommissionAmount = CONVERT(decimal(18,2), ROUND(PaymentAmount * 0.01, 0))
            WHERE CommissionAmount = 0
              AND PaymentAmount > 0
              AND PaymentDate < '2026-12-01'
              AND OperationType IN (N'Renewal', N'ReceivePayment', N'ClientTopUp');
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF COL_LENGTH(N'dbo.PaymentTransactions', N'CommissionAmount') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[PaymentTransactions] DROP CONSTRAINT [DF_PaymentTransactions_CommissionAmount];
                ALTER TABLE [dbo].[PaymentTransactions] DROP COLUMN [CommissionAmount];
            END
            """);
    }
}
