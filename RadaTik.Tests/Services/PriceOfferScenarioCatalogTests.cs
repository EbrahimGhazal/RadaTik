using RadaTik.Models;
using RadaTik.Services.PriceOffers;
using Xunit;

namespace RadaTik.Tests.Services;

public class PriceOfferScenarioCatalogTests
{
    [Fact]
    public void All_Contains_Eight_Distinct_Scenarios()
    {
        Assert.Equal(8, PriceOfferScenarioCatalog.All.Count);
        Assert.Equal(8, PriceOfferScenarioCatalog.All.Select(x => x.Scenario).Distinct().Count());
        Assert.Equal(8, PriceOfferScenarioCatalog.All.Select(x => x.Key).Distinct().Count());
    }

    [Theory]
    [InlineData(CompanyPriceOfferScenario.NewSubscriber)]
    [InlineData(CompanyPriceOfferScenario.SpeedUpgrade)]
    [InlineData(CompanyPriceOfferScenario.EarlyRenewal)]
    [InlineData(CompanyPriceOfferScenario.SeasonalArea)]
    [InlineData(CompanyPriceOfferScenario.Retention)]
    [InlineData(CompanyPriceOfferScenario.UnifiedPrice)]
    [InlineData(CompanyPriceOfferScenario.StrategicVip)]
    [InlineData(CompanyPriceOfferScenario.OutageCompensation)]
    public void Each_Scenario_Has_Steps_And_Defaults(CompanyPriceOfferScenario scenario)
    {
        PriceOfferScenarioTemplate? template = PriceOfferScenarioCatalog.Get(scenario);
        Assert.NotNull(template);
        Assert.False(string.IsNullOrWhiteSpace(template!.TitleAr));
        Assert.False(string.IsNullOrWhiteSpace(template.GoalAr));
        Assert.NotEmpty(template.StepsAr);
        Assert.True(template.StepsAr.Count >= 4);
        Assert.False(string.IsNullOrWhiteSpace(template.DefaultSocialTopic));
        Assert.False(string.IsNullOrWhiteSpace(template.DefaultReason));
    }

    [Fact]
    public void ResolveAction_Respects_Supported_Modes()
    {
        PriceOfferScenarioTemplate newSub = PriceOfferScenarioCatalog.Get(CompanyPriceOfferScenario.NewSubscriber)!;
        Assert.Equal(
            CompanyPriceOfferPrimaryAction.WalletTopUp,
            PriceOfferScenarioCatalog.ResolveAction(newSub, CompanyPriceOfferPrimaryAction.WalletTopUp));
        Assert.Equal(
            CompanyPriceOfferPrimaryAction.VipDiscount,
            PriceOfferScenarioCatalog.ResolveAction(newSub, CompanyPriceOfferPrimaryAction.ProfilePrice));

        PriceOfferScenarioTemplate upgrade = PriceOfferScenarioCatalog.Get(CompanyPriceOfferScenario.SpeedUpgrade)!;
        Assert.Equal(
            CompanyPriceOfferPrimaryAction.VipDiscount,
            PriceOfferScenarioCatalog.ResolveAction(upgrade, CompanyPriceOfferPrimaryAction.VipDiscount));
        Assert.Equal(
            CompanyPriceOfferPrimaryAction.ProfilePrice,
            PriceOfferScenarioCatalog.ResolveAction(upgrade, CompanyPriceOfferPrimaryAction.ProfilePrice));
    }

    [Fact]
    public void GetByKey_Resolves_All_Template_Keys()
    {
        foreach (PriceOfferScenarioTemplate template in PriceOfferScenarioCatalog.All)
        {
            Assert.Same(template, PriceOfferScenarioCatalog.GetByKey(template.Key));
        }
    }
}
