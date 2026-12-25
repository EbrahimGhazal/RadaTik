using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Models.Business;
using RadaTik.Services;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class FinancialPostingServiceTests
{
    [Fact]
    public async Task SubscriptionCollected_PostsWalletAgainstServiceRevenue()
    {
        await using ApplicationDbContext db = CreateDb();
        FinancialPostingService posting = new(Ledger(db));

        (bool ok, string msg) = await posting.PostSubscriptionCollectedAsync(
            companyNetworkId: 7,
            paymentTransactionId: 42,
            entryDate: new DateTime(2026, 10, 20),
            currency: PricingCurrency.SYP_New,
            amount: 1000m,
            userId: "user-1");

        Assert.True(ok, msg);
        JournalEntry entry = Assert.Single(await PostedAsync(db, JournalSourceType.SubscriptionCollected, 42));
        Assert.Equal(1000m, Debit(entry, CompanyAccountingService.WalletAccountCode));
        Assert.Equal(1000m, Credit(entry, CompanyAccountingService.ServiceRevenueAccountCode));
    }

    [Fact]
    public async Task PayrollPaid_PostsSalaryAgainstCash()
    {
        await using ApplicationDbContext db = CreateDb();
        FinancialPostingService posting = new(Ledger(db));

        (bool ok, string msg) = await posting.PostPayrollPaidAsync(
            companyNetworkId: 7,
            payrollPaymentId: 9,
            entryDate: new DateTime(2026, 10, 20),
            currency: PricingCurrency.SYP_New,
            amount: 250m,
            description: "راتب تجريبي",
            userId: "user-1");

        Assert.True(ok, msg);
        JournalEntry entry = Assert.Single(await PostedAsync(db, JournalSourceType.PayrollPayment, 9));
        Assert.Equal(250m, Debit(entry, CompanyAccountingService.SalaryExpenseAccountCode));
        Assert.Equal(250m, Credit(entry, CompanyAccountingService.CashAccountCode));
    }

    [Fact]
    public async Task Reconciliation_SurfacesWalletCashAndJournalLayers()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network
        {
            Id = 7,
            Name = "شركة",
            Balance = 500m,
            BalanceUsd = 10m
        });
        db.CashBoxes.Add(new CashBox
        {
            OwnerType = CashBoxOwnerType.Network,
            OwnerId = 7,
            Balance = 200m,
            BalanceUsd = 5m,
            CreatedAt = DateTime.Now,
            UpdatedAt = DateTime.Now
        });
        await db.SaveChangesAsync();

        CompanyAccountingService ledger = Ledger(db);
        FinancialPostingService posting = new(ledger);
        await posting.PostSubscriptionCollectedAsync(7, 1, DateTime.Today, PricingCurrency.SYP_New, 500m, "u1");
        await posting.PostPayrollPaidAsync(7, 2, DateTime.Today, PricingCurrency.SYP_New, 200m, "راتب", "u1");

        FinancialReconciliationSnapshot snap = await new FinancialReconciliationService(db).GetSnapshotAsync(7);

        Assert.Equal(200m, snap.CashBoxBalanceSyp);
        Assert.Equal(500m, snap.WalletBalanceSyp);
        Assert.Equal(500m, snap.JournalWalletBalanceSyp);
        Assert.Equal(-200m, snap.JournalCashBalanceSyp);
        Assert.Equal(500m, snap.SubscriptionRevenuePostedSypThisMonth);
        Assert.Equal(200m, snap.PayrollExpensePostedSypThisMonth);
    }

    private static async Task<List<JournalEntry>> PostedAsync(
        ApplicationDbContext db,
        JournalSourceType sourceType,
        int sourceId) =>
        await db.JournalEntries
            .Include(entry => entry.Lines)
            .ThenInclude(line => line.ChartOfAccount)
            .Where(entry => entry.SourceType == sourceType
                && entry.SourceId == sourceId
                && entry.Status == JournalEntryStatus.Posted)
            .ToListAsync();

    private static decimal Debit(JournalEntry entry, string code) =>
        entry.Lines.Where(line => line.ChartOfAccount?.Code == code).Sum(line => line.Debit);

    private static decimal Credit(JournalEntry entry, string code) =>
        entry.Lines.Where(line => line.ChartOfAccount?.Code == code).Sum(line => line.Credit);

    private static CompanyAccountingService Ledger(ApplicationDbContext db) =>
        new(db, new AccountingPeriodCloseService(db));

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
