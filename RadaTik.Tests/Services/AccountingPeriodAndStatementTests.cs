using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Models.Business;
using RadaTik.Services;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class AccountingPeriodAndStatementTests
{
    [Fact]
    public async Task ClosedPeriod_BlocksNewPostedEntries()
    {
        await using ApplicationDbContext db = CreateDb();
        AccountingPeriodCloseService periods = new(db);
        CompanyAccountingService ledger = new(db, periods);
        FinancialPostingService posting = new(ledger);

        Assert.True((await periods.CloseMonthAsync(7, 2026, 10, "u1", null)).Success);
        (bool ok, string msg) = await posting.PostSubscriptionCollectedAsync(
            7, 1, new DateTime(2026, 10, 15), PricingCurrency.SYP_New, 100m, "u1");

        Assert.False(ok);
        Assert.Contains("مقفلة", msg);
        Assert.Empty(db.JournalEntries);
    }

    [Fact]
    public async Task ProfitAndLoss_SeparatesRevenueAndExpense()
    {
        await using ApplicationDbContext db = CreateDb();
        AccountingPeriodCloseService periods = new(db);
        CompanyAccountingService ledger = new(db, periods);
        FinancialPostingService posting = new(ledger);

        Assert.True((await posting.PostSubscriptionCollectedAsync(
            7, 1, new DateTime(2026, 10, 5), PricingCurrency.SYP_New, 400m, "u1")).Success);
        Assert.True((await posting.PostPayrollPaidAsync(
            7, 2, new DateTime(2026, 10, 8), PricingCurrency.SYP_New, 150m, "راتب", "u1")).Success);

        ProfitAndLossStatement pl = await new FinancialStatementService(db).BuildProfitAndLossAsync(
            7, new DateTime(2026, 10, 1), new DateTime(2026, 10, 31), PricingCurrency.SYP_New);

        Assert.Equal(400m, pl.TotalRevenue);
        Assert.Equal(150m, pl.TotalExpense);
        Assert.Equal(250m, pl.NetIncome);
    }

    [Fact]
    public async Task BalanceSheet_IncludesRetainedEarnings()
    {
        await using ApplicationDbContext db = CreateDb();
        CompanyAccountingService ledger = new(db, new AccountingPeriodCloseService(db));
        FinancialPostingService posting = new(ledger);

        Assert.True((await posting.PostSubscriptionCollectedAsync(
            7, 1, new DateTime(2026, 9, 1), PricingCurrency.SYP_New, 300m, "u1")).Success);

        BalanceSheetStatement sheet = await new FinancialStatementService(db).BuildBalanceSheetAsync(
            7, new DateTime(2026, 9, 30), PricingCurrency.SYP_New);

        Assert.Equal(300m, sheet.TotalAssets);
        Assert.Equal(300m, sheet.RetainedEarnings);
        Assert.Equal(sheet.TotalAssets, sheet.TotalLiabilitiesAndEquity);
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
