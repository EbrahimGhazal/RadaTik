using RadaTik.Constants;
using RadaTik.Domain.Common;
using RadaTik.Domain.MikroTik;
using RadaTik.Models;
using RadaTik.Security;
using Xunit;

namespace RadaTik.Tests.Domain;

public sealed class MikroTikServerProvisionChargePolicyTests
{
    [Fact]
    public void Evaluate_WithinFreeUnits_DoesNotCharge()
    {
        MikroTikServerProvisionChargePolicy.Decision decision = MikroTikServerProvisionChargePolicy.Evaluate(
            activeServersInCompanyScope: 0,
            freeInitialUnits: 1,
            initialPricing: OneTime(5000m),
            renewalPricing: Monthly(1000m));

        Assert.False(decision.ShouldChargeNow);
        Assert.Equal(0m, decision.OneTimeChargeAmountSyp);
        Assert.True(decision.PricingConfigured);
    }

    [Fact]
    public void Evaluate_BeyondFreeUnits_WithoutPricing_MarksUnconfigured()
    {
        MikroTikServerProvisionChargePolicy.Decision decision = MikroTikServerProvisionChargePolicy.Evaluate(
            activeServersInCompanyScope: 1,
            freeInitialUnits: 1,
            initialPricing: null,
            renewalPricing: null);

        Assert.True(decision.ShouldChargeNow);
        Assert.False(decision.PricingConfigured);
    }

    [Fact]
    public void EnsureAffordable_WhenBalanceTooLow_Fails()
    {
        MikroTikServerProvisionChargePolicy.Decision decision = new(
            ShouldChargeNow: true,
            OneTimeChargeAmountSyp: 2000m,
            PricingConfigured: true);

        ServiceResult result = MikroTikServerProvisionChargePolicy.EnsureAffordable(500m, decision);

        Assert.False(result.IsSuccess);
        Assert.Equal(AppMessages.InsufficientBalance, result.ErrorMessage);
    }

    [Theory]
    [InlineData(null, 8728, false)]
    [InlineData("  ", 8728, false)]
    [InlineData("mt.local", 0, false)]
    [InlineData("mt.local", 8728, true)]
    public void TryCreate_Endpoint_ValidatesHostAndPort(string? host, int port, bool ok)
    {
        ServiceResult<MikroTikServerEndpoint> result = MikroTikServerEndpoint.TryCreate(host, port);
        Assert.Equal(ok, result.IsSuccess);
        if (ok)
        {
            Assert.Equal("mt.local", result.Value.Host);
            Assert.Equal(8728, result.Value.Port);
        }
    }

    private static FeaturePricing OneTime(decimal amount) => new()
    {
        FeatureKey = FeatureKeys.MikroTikServers,
        BillingPeriod = PricingBillingPeriod.OneTime,
        ChargeUnit = PricingChargeUnit.PerServer,
        AmountSYP = amount,
        IsActive = true
    };

    private static FeaturePricing Monthly(decimal amount) => new()
    {
        FeatureKey = FeatureKeys.MikroTikServers,
        BillingPeriod = PricingBillingPeriod.Monthly,
        ChargeUnit = PricingChargeUnit.PerServer,
        AmountSYP = amount,
        IsActive = true
    };
}
