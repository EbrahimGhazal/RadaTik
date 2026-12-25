using Microsoft.Extensions.Options;
using Moq;
using RadaTik.Models;
using RadaTik.Models.Business;
using RadaTik.Services;
using RadaTik.Services.ClientPortal;
using RadaTik.Services.Clients;
using RadaTik.Services.Payments;
using RadaTik.Services.Payments.ShamCash;
using RadaTik.ViewModels.ClientPortal;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class ClientPortalRenewalPageServiceTests
{
    private static IClientPaymentIntentService MockSmartPay(bool enabled = false)
    {
        Mock<IClientPaymentIntentService> smartPay = new();
        smartPay.Setup(s => s.IsEnabledForClientNetworkAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(enabled);
        return smartPay.Object;
    }

    private static ISmartPaySettingsService MockSettings(
        OverdueRenewalPolicy policy = OverdueRenewalPolicy.OneMonthOnly,
        int? companyNetworkId = 10)
    {
        Mock<ISmartPaySettingsService> settings = new();
        settings.Setup(s => s.GetOptionsForNetworkAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SmartPayCompanyOptions { OverdueRenewalPolicy = policy });
        settings.Setup(s => s.ResolveCompanyNetworkIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(companyNetworkId);
        return settings.Object;
    }

    private static IOptions<ShamCashEpayOptions> MockEpay(bool configured = false, int? pilot = 10)
    {
        ShamCashEpayOptions options = new()
        {
            Enabled = configured,
            BaseUrl = configured ? ShamCashEpayApiContract.DefaultStagingBaseUrl : string.Empty,
            AgentKey = configured ? "agent" : string.Empty,
            SecretKey = configured ? "c2VjcmV0c2VjcmV0c2VjcmV0c2VjcmV0c2VjcmV0c2U=" : string.Empty,
            PilotSingleCompanyNetworkId = pilot,
            WrittenMultiCompanyApprovalOnFile = false
        };
        return Options.Create(options);
    }

    [Fact]
    public async Task BuildPageAsync_EnoughBalance_ReadyToRenew()
    {
        Mock<IClientVipPolicyService> vip = new();
        vip.Setup(v => v.ApplyMonthlyPriceAsync(It.IsAny<Client>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((100m, 15m, 115m));

        Mock<IClientRenewalGuardService> guard = new();
        guard.Setup(g => g.CheckBlockingInvoicesAsync(1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RenewalBlockResult
            {
                CanRenew = true,
                PendingInvoicesCount = 0,
                TotalOutstanding = 0m
            });

        Client client = new()
        {
            Id = 1,
            Name = "c",
            UserName = "u",
            Password = "p",
            SID = "1",
            PhoneNumber = "0",
            NetworkId = 10,
            Balance = 200m,
            AccountExpirationDate = DateTime.Now.AddDays(3),
            LastRenewalDate = DateTime.Now.Date,
            IsActive = true,
            Profile = new Profile { Name = "باقة ذهبية", VATPercentage = 15m, Price = 100m }
        };

        ClientPortalRenewalPageService sut = new(
            vip.Object,
            guard.Object,
            MockSmartPay(enabled: true),
            MockSettings(),
            MockEpay(configured: true));
        RenewSubscriptionViewModel model = await sut.BuildPageAsync(client);

        Assert.Equal(1, model.ClientId);
        Assert.Equal(200m, model.WalletBalance);
        Assert.False(model.HasBlockingInvoices);
        Assert.True(model.SmartPayEnabled);
        Assert.True(model.ShamCashApiPayEnabled);
        Assert.True(model.IsRenewedThisMonth);
        Assert.Single(model.DueSubscriptions);
        RenewSubscriptionItemViewModel item = model.DueSubscriptions[0];
        Assert.Equal(115m, item.AmountDue);
        Assert.True(item.CanRenewFromWallet);
        Assert.Equal("جاهز للتجديد", item.PaymentStatus);
        Assert.Equal("ينتهي قريباً", item.SubscriptionStatus);
    }

    [Fact]
    public async Task BuildPageAsync_BlockingInvoices_DisablesWalletRenew()
    {
        Mock<IClientVipPolicyService> vip = new();
        vip.Setup(v => v.ApplyMonthlyPriceAsync(It.IsAny<Client>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((100m, 15m, 115m));

        Mock<IClientRenewalGuardService> guard = new();
        guard.Setup(g => g.CheckBlockingInvoicesAsync(1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RenewalBlockResult
            {
                CanRenew = false,
                PendingInvoicesCount = 2,
                TotalOutstanding = 450m
            });

        Client client = new()
        {
            Id = 1,
            Name = "c",
            UserName = "u",
            Password = "p",
            SID = "1",
            PhoneNumber = "0",
            NetworkId = 10,
            Balance = 500m,
            AccountExpirationDate = DateTime.Now.AddDays(20),
            IsActive = true,
            Profile = new Profile { Name = "باقة", VATPercentage = 15m, Price = 100m }
        };

        ClientPortalRenewalPageService sut = new(
            vip.Object,
            guard.Object,
            MockSmartPay(),
            MockSettings(),
            MockEpay());
        RenewSubscriptionViewModel model = await sut.BuildPageAsync(client);

        Assert.True(model.HasBlockingInvoices);
        Assert.False(model.ShamCashApiPayEnabled);
        Assert.Equal(2, model.BlockingInvoicesCount);
        Assert.Equal(450m, model.BlockingInvoicesTotal);
        Assert.False(model.DueSubscriptions[0].CanRenewFromWallet);
        Assert.Equal("معلّق بسبب فواتير صيانة مستحقة", model.DueSubscriptions[0].PaymentStatus);
    }

    [Fact]
    public async Task BuildPageAsync_PayArrears_MultipliesAmountDue()
    {
        Mock<IClientVipPolicyService> vip = new();
        vip.Setup(v => v.ApplyMonthlyPriceAsync(It.IsAny<Client>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((100m, 0m, 100m));

        Mock<IClientRenewalGuardService> guard = new();
        guard.Setup(g => g.CheckBlockingInvoicesAsync(1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RenewalBlockResult { CanRenew = true });

        DateTime expired = DateTime.Now.Date.AddMonths(-2).AddDays(-5);
        Client client = new()
        {
            Id = 1,
            Name = "c",
            UserName = "u",
            Password = "p",
            SID = "1",
            PhoneNumber = "0",
            NetworkId = 10,
            Balance = 5000m,
            AccountExpirationDate = expired,
            IsActive = false,
            Profile = new Profile { Name = "باقة", VATPercentage = 0m, Price = 100m }
        };

        int pending = RadaTik.Domain.CollectionPoint.SubscriptionRenewalMath.ResolveBillableMonths(
            expired,
            DateTime.Now,
            OverdueRenewalPolicy.PayArrears);

        ClientPortalRenewalPageService sut = new(
            vip.Object,
            guard.Object,
            MockSmartPay(),
            MockSettings(OverdueRenewalPolicy.PayArrears),
            MockEpay());
        RenewSubscriptionViewModel model = await sut.BuildPageAsync(client);

        Assert.Equal(100m * pending, model.DueSubscriptions[0].AmountDue);
        Assert.True(pending >= 2);
    }
}
