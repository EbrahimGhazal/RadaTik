using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services.Profiles;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class ProfileCompanyWalletVatResolveTests
{
    [Fact]
    public async Task Resolve_UsesCompanyOverride_WhenSet()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "Co", ProfilePriceTaxPercentage = 7.5m });
        db.FeaturePricings.Add(new FeaturePricing
        {
            FeatureKey = FeatureKeys.ProfilePriceTax,
            BillingPeriod = PricingBillingPeriod.OneTime,
            ChargeUnit = PricingChargeUnit.Flat,
            AmountSYP = 15m,
            IsActive = true
        });
        await db.SaveChangesAsync();

        ProfileCompanyWalletService sut = new(db, new FakeImportPricing());
        decimal tax = await sut.ResolveSystemProfileVatPercentageAsync(1);

        Assert.Equal(7.5m, tax);
    }

    [Fact]
    public async Task Resolve_FallsBackToCatalog_WhenCompanyOverrideNull()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "Co", ProfilePriceTaxPercentage = null });
        db.FeaturePricings.Add(new FeaturePricing
        {
            FeatureKey = FeatureKeys.ProfilePriceTax,
            BillingPeriod = PricingBillingPeriod.OneTime,
            ChargeUnit = PricingChargeUnit.Flat,
            AmountSYP = 12m,
            IsActive = true
        });
        await db.SaveChangesAsync();

        ProfileCompanyWalletService sut = new(db, new FakeImportPricing());
        decimal tax = await sut.ResolveSystemProfileVatPercentageAsync(1);

        Assert.Equal(12m, tax);
    }

    [Fact]
    public async Task Resolve_UsesParentCompanyOverride_ForChildNetwork()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "Co", ProfilePriceTaxPercentage = 9m });
        db.Networks.Add(new Network { Id = 2, Name = "Branch", ParentNetworkId = 1, ProfilePriceTaxPercentage = null });
        db.FeaturePricings.Add(new FeaturePricing
        {
            FeatureKey = FeatureKeys.ProfilePriceTax,
            BillingPeriod = PricingBillingPeriod.OneTime,
            ChargeUnit = PricingChargeUnit.Flat,
            AmountSYP = 15m,
            IsActive = true
        });
        await db.SaveChangesAsync();

        ProfileCompanyWalletService sut = new(db, new FakeImportPricing());
        decimal tax = await sut.ResolveSystemProfileVatPercentageAsync(2);

        Assert.Equal(9m, tax);
    }

    [Fact]
    public async Task ApplyVat_UpdatesCompanyAndBranchProfiles()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "Co", ProfilePriceTaxPercentage = 8m });
        db.Networks.Add(new Network { Id = 2, Name = "Branch", ParentNetworkId = 1 });
        db.Profiles.Add(new Profile { Id = 10, NetworkId = 1, Name = "A", Price = 100m, VATPercentage = 15m });
        db.Profiles.Add(new Profile { Id = 11, NetworkId = 2, Name = "B", Price = 200m, VATPercentage = 15m });
        await db.SaveChangesAsync();

        ProfileCompanyWalletService sut = new(db, new FakeImportPricing());
        int updated = await sut.ApplyVatPercentageToCompanyProfilesAsync(1, 8m, "tester");

        Assert.Equal(2, updated);
        Assert.All(await db.Profiles.ToListAsync(), p => Assert.Equal(8m, p.VATPercentage));
    }

    [Fact]
    public async Task ApplyCatalogVat_SkipsCompaniesWithOverride()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "OverrideCo", ProfilePriceTaxPercentage = 7m });
        db.Networks.Add(new Network { Id = 2, Name = "DefaultCo", ProfilePriceTaxPercentage = null });
        db.Profiles.Add(new Profile { Id = 20, NetworkId = 1, Name = "O", Price = 100m, VATPercentage = 7m });
        db.Profiles.Add(new Profile { Id = 21, NetworkId = 2, Name = "D", Price = 100m, VATPercentage = 15m });
        await db.SaveChangesAsync();

        ProfileCompanyWalletService sut = new(db, new FakeImportPricing());
        int updated = await sut.ApplyCatalogVatToCompaniesWithoutOverrideAsync(12m, "tester");

        Assert.Equal(1, updated);
        Assert.Equal(7m, (await db.Profiles.SingleAsync(p => p.Id == 20)).VATPercentage);
        Assert.Equal(12m, (await db.Profiles.SingleAsync(p => p.Id == 21)).VATPercentage);
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }

    private sealed class FakeImportPricing : IProfileImportPricingService
    {
        public Task<decimal> GetProfileImportUnitPriceAsync(CancellationToken ct = default)
            => Task.FromResult(0m);

        public Task<decimal> GetCompanyWalletBalanceAsync(int companyNetworkId, CancellationToken ct = default)
            => Task.FromResult(0m);

        public Task<ProfileImportChargeEstimate> CalculateProfileChargeAsync(
            int companyNetworkId,
            int unitsCount,
            CancellationToken ct = default)
            => Task.FromResult(new ProfileImportChargeEstimate
            {
                UnitPrice = 0m,
                TotalCharge = 0m,
                WalletBalance = 0m,
                HasSufficientBalance = true
            });
    }
}
