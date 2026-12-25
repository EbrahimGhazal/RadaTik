using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Moq;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Models.Business;
using RadaTik.Security;
using RadaTik.Services;
using RadaTik.ViewModels.Onboarding;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class CompanyLaunchWizardServiceTests
{
    [Fact]
    public async Task GetAsync_OrdersRequiredSteps_AndMarksWalletCompleteWhenFunded()
    {
        await using ApplicationDbContext db = CreateDb();
        await SeedBaseAsync(db, balance: 200m, settingsDone: false);

        CompanyLaunchWizardService sut = CreateSut(db);
        CompanyLaunchWizardViewModel? model = await sut.GetAsync("admin-1", 1);

        Assert.NotNull(model);
        Assert.True(model!.AllRequiredComplete);
        Assert.Equal(CompanyLaunchStepKeys.Settings, model.CurrentStepKey);
        Assert.True(model.Steps.First(s => s.Key == CompanyLaunchStepKeys.Wallet).IsCompleted);
        Assert.False(model.Steps.First(s => s.Key == CompanyLaunchStepKeys.Settings).IsCompleted);
        Assert.Equal(CompanyLaunchStepKind.Recommended, model.Steps.First(s => s.Key == CompanyLaunchStepKeys.Settings).Kind);
    }

    [Fact]
    public async Task SkipStepAsync_AllowsCapitalBecauseWizardIsOptional()
    {
        await using ApplicationDbContext db = CreateDb();
        await SeedBaseAsync(db, balance: 200m, settingsDone: true);

        CompanyLaunchWizardService sut = CreateSut(db);
        Assert.True(await sut.SkipStepAsync(1, CompanyLaunchStepKeys.Capital));
    }

    [Fact]
    public async Task GetAsync_AfterSettings_RequiresFinanceThenCapital()
    {
        await using ApplicationDbContext db = CreateDb();
        await SeedBaseAsync(db, balance: 200m, settingsDone: true);
        await new CompanyAccountingService(db, new AccountingPeriodCloseService(db))
            .EnsureDefaultChartOfAccountsAsync(1);

        CompanyLaunchWizardService sut = CreateSut(db);
        CompanyLaunchWizardViewModel? model = await sut.GetAsync("admin-1", 1);

        Assert.NotNull(model);
        Assert.Equal(CompanyLaunchStepKeys.Finance, model!.CurrentStepKey);
        Assert.False(model.Steps.First(s => s.Key == CompanyLaunchStepKeys.Finance).IsCompleted);
    }

    [Fact]
    public async Task AcknowledgeFinance_ThenRequiresOpeningCapital()
    {
        await using ApplicationDbContext db = CreateDb();
        await SeedBaseAsync(db, balance: 200m, settingsDone: true);
        CompanyAccountingService accounting = new(db, new AccountingPeriodCloseService(db));
        await accounting.EnsureDefaultChartOfAccountsAsync(1);

        CompanyLaunchWizardService sut = CreateSut(db, accounting);
        Assert.True(await sut.AcknowledgeFinanceAsync(1));

        CompanyLaunchWizardViewModel? model = await sut.GetAsync("admin-1", 1);
        Assert.NotNull(model);
        Assert.Equal(CompanyLaunchStepKeys.Capital, model!.CurrentStepKey);
        Assert.True(model.Steps.First(s => s.Key == CompanyLaunchStepKeys.Finance).IsCompleted);
    }

    [Fact]
    public async Task SkipStepAsync_AllowsRecommendedWarehouse()
    {
        await using ApplicationDbContext db = CreateDb();
        await SeedBaseAsync(db, balance: 200m, settingsDone: true);
        db.CompanySettings.First().SetupCompleted = true;
        await db.SaveChangesAsync();

        CompanyLaunchWizardService sut = CreateSut(db);
        Assert.True(await sut.SkipStepAsync(1, CompanyLaunchStepKeys.Warehouse));

        CompanyLaunchWizardViewModel? model = await sut.GetAsync("admin-1", 1);
        Assert.NotNull(model);
        CompanyLaunchWizardStep warehouse = model!.Steps.First(s => s.Key == CompanyLaunchStepKeys.Warehouse);
        Assert.True(warehouse.IsSkipped);
        Assert.True(warehouse.CountsAsDone);
    }

    [Fact]
    public async Task PostOpeningCapital_ThenWizardAdvancesPastCapital()
    {
        await using ApplicationDbContext db = CreateDb();
        await SeedBaseAsync(db, balance: 200m, settingsDone: true);
        CompanyAccountingService accounting = new(db, new AccountingPeriodCloseService(db));
        await accounting.EnsureDefaultChartOfAccountsAsync(1);

        CompanyLaunchWizardService sut = CreateSut(db, accounting);
        Assert.True(await sut.AcknowledgeFinanceAsync(1));
        (bool ok, string _) = await accounting.PostOpeningCapitalAsync(
            1, 5000m, PricingCurrency.SYP_New, CompanyAccountingService.CashAccountCode, "admin-1");
        Assert.True(ok);

        CompanyLaunchWizardViewModel? model = await sut.GetAsync("admin-1", 1);

        Assert.NotNull(model);
        Assert.True(model!.Steps.First(s => s.Key == CompanyLaunchStepKeys.Capital).IsCompleted);
        Assert.Equal(CompanyLaunchStepKeys.Towers, model.CurrentStepKey);
    }

    [Fact]
    public async Task PostOpeningCapital_IsIdempotent()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "شركة", Balance = 100m });
        await db.SaveChangesAsync();

        CompanyAccountingService accounting = new(db, new AccountingPeriodCloseService(db));
        Assert.True((await accounting.PostOpeningCapitalAsync(
            1, 1000m, PricingCurrency.SYP_New, CompanyAccountingService.WalletAccountCode, "u1")).Success);

        (bool secondOk, string secondMsg) = await accounting.PostOpeningCapitalAsync(
            1, 2000m, PricingCurrency.SYP_New, CompanyAccountingService.CashAccountCode, "u1");

        Assert.False(secondOk);
        Assert.Contains("مسبقاً", secondMsg);
        Assert.Equal(1, db.JournalEntries.Count(e => e.SourceType == JournalSourceType.OpeningCapital));
    }

    private static CompanyLaunchWizardService CreateSut(
        ApplicationDbContext db,
        CompanyAccountingService? accounting = null)
    {
        accounting ??= new CompanyAccountingService(db, new AccountingPeriodCloseService(db));
        Mock<IUserStore<ApplicationUser>> store = new();
        Mock<UserManager<ApplicationUser>> users = new(
            store.Object, null!, null!, null!, null!, null!, null!, null!, null!);
        users.Setup(m => m.IsInRoleAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()))
            .ReturnsAsync(false);

        return new CompanyLaunchWizardService(
            db,
            users.Object,
            new CompanyWalletOnboardingFundingService(db),
            accounting);
    }

    private static async Task SeedBaseAsync(ApplicationDbContext db, decimal balance, bool settingsDone)
    {
        db.FeaturePricings.Add(new FeaturePricing
        {
            FeatureKey = FeatureKeys.Networks,
            BillingPeriod = PricingBillingPeriod.OneTime,
            ChargeUnit = PricingChargeUnit.PerNetwork,
            AmountSYP = 100m,
            IsActive = true
        });
        db.Networks.Add(new Network { Id = 1, Name = "شركة", Balance = balance });
        db.Users.Add(new ApplicationUser
        {
            Id = "admin-1",
            UserName = "admin1",
            NormalizedUserName = "ADMIN1",
            Email = "a@t.com",
            NormalizedEmail = "A@T.COM",
            NetworkId = 1,
            IsActive = true,
            MustChangePassword = false
        });
        if (settingsDone)
        {
            db.CompanySettings.Add(new CompanySettings
            {
                CompanyNetworkId = 1,
                SetupCompleted = true,
                SetupCompletedAtUtc = DateTime.UtcNow,
                CreatedAtUtc = DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow
            });
        }

        await db.SaveChangesAsync();
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
