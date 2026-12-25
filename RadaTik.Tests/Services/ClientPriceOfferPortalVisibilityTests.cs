using RadaTik.Models;
using RadaTik.Services.PriceOffers;
using Xunit;

namespace RadaTik.Tests.Services;

public class ClientPriceOfferPortalVisibilityTests
{
    [Fact]
    public void ProfilePrice_Offer_Is_Visible_To_Any_Client_On_Network()
    {
        CompanyPriceOffer offer = new()
        {
            ActionMode = CompanyPriceOfferPrimaryAction.ProfilePrice,
            Scenario = CompanyPriceOfferScenario.UnifiedPrice
        };
        Client client = new() { Id = 9, NetworkId = 1 };
        Assert.True(ClientPriceOfferPortalService.IsVisibleToClient(offer, client));
    }

    [Fact]
    public void Targeted_Vip_Offer_Requires_Client_Id()
    {
        CompanyPriceOffer offer = new()
        {
            ActionMode = CompanyPriceOfferPrimaryAction.VipDiscount,
            Scenario = CompanyPriceOfferScenario.Retention,
            ClientIdsJson = "[5,8]"
        };

        Assert.True(ClientPriceOfferPortalService.IsVisibleToClient(offer, new Client { Id = 8, NetworkId = 1 }));
        Assert.False(ClientPriceOfferPortalService.IsVisibleToClient(offer, new Client { Id = 3, NetworkId = 1 }));
    }

    [Fact]
    public void NewSubscriber_AutoApply_Is_Visible_Network_Wide()
    {
        CompanyPriceOffer offer = new()
        {
            ActionMode = CompanyPriceOfferPrimaryAction.VipDiscount,
            Scenario = CompanyPriceOfferScenario.NewSubscriber,
            AutoApplyToNewSubscribers = true
        };
        Assert.True(ClientPriceOfferPortalService.IsVisibleToClient(offer, new Client { Id = 99, NetworkId = 2 }));
    }
}
