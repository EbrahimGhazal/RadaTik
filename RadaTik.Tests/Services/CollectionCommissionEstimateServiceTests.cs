using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services.Payments;
using RadaTik.Services.PricingPolicies;
using Xunit;

namespace RadaTik.Tests.Services;

public class CollectionCommissionEstimateServiceTests
{
    [Fact]
    public async Task Estimate_Uses_Active_Percent_Pricing()
    {
        await using ApplicationDbContext db = CreateDb();
        db.FeaturePricings.Add(new FeaturePricing
        {
            FeatureKey = FeatureKeys.CollectionCommission,
            ChargeUnit = PricingChargeUnit.PercentOfCollectedAmount,
            AmountSYP = 2.5m,
            IsActive = true,
            BillingPeriod = PricingBillingPeriod.OneTime
        });
        await db.SaveChangesAsync();

        CollectionCommissionEstimateService svc = new(
            db,
            new CollectionCommissionPricingResolver([new PercentageCollectionCommissionPricingStrategy()]));

        CollectionCommissionEstimate estimate = await svc.EstimateAsync(100_000m);
        Assert.True(estimate.HasPricing);
        Assert.Equal(2.5m, estimate.Percent);
        Assert.Equal(2500m, estimate.EstimatedFeeSyp);

        CollectionCommissionEstimate wallet = svc.DescribeForPurpose(
            estimate, ClientPaymentIntentPurpose.WalletTopUp, 100_000m);
        Assert.Contains("لاحقاً", wallet.SummaryArabic);

        CollectionCommissionEstimate renew = svc.DescribeForPurpose(
            estimate, ClientPaymentIntentPurpose.AutoAllocate, 100_000m);
        Assert.Equal(2500m, renew.EstimatedFeeSyp);
        Assert.Contains("محفظة الشركة", renew.SummaryArabic);
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
