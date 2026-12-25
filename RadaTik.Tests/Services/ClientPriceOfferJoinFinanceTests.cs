using Microsoft.EntityFrameworkCore;
using Moq;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services.Clients;
using RadaTik.Services.PriceOffers;
using Xunit;

namespace RadaTik.Tests.Services;

public class ClientPriceOfferJoinFinanceTests
{
    [Fact]
    public async Task Join_Without_Balance_Schedules_And_Freezes_Quoted_Amount()
    {
        await using ApplicationDbContext db = CreateDb();
        (Network company, Client client, CompanyPriceOffer offer) = await SeedAsync(db, clientBalance: 100m, profilePrice: 5000m);

        Mock<IClientPortalSelfRenewOrchestrator> renew = new();
        Mock<IClientVipPolicyService> vip = new();
        vip.Setup(v => v.ApplyMonthlyPriceAsync(It.IsAny<Client>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((5000m, 0m, 5000m));
        Mock<IClientMikroTikLifecycleService> lifecycle = new();

        ClientPriceOfferPortalService portal = new(db);
        ClientPriceOfferJoinService join = new(db, portal, renew.Object, vip.Object, lifecycle.Object);

        db.CompanyPriceOfferAcknowledgements.Add(new CompanyPriceOfferAcknowledgement
        {
            OfferId = offer.Id,
            ClientId = client.Id,
            Confirmed = true,
            ConfirmedByUserId = "user-1",
            SeenAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        ClientPriceOfferJoinResult result = await join.JoinAsync(client.Id, offer.Id, "user-1");

        Assert.True(result.Ok);
        Assert.True(result.Scheduled);
        CompanyPriceOfferAcknowledgement ack = await db.CompanyPriceOfferAcknowledgements.SingleAsync();
        Assert.Equal(PriceOfferJoinFinanceStatus.Scheduled, ack.JoinFinanceStatus);
        Assert.Equal(5000m, ack.QuotedAmountDue);
        Assert.NotNull(ack.JoinScheduledAtUtc);
        renew.Verify(r => r.ExecuteAsync(It.IsAny<ClientPortalSelfRenewCommand>(), It.IsAny<CancellationToken>()), Times.Never);
        _ = company;
    }

    [Fact]
    public async Task Activate_Uses_Frozen_Quote_Even_If_Price_Changes()
    {
        await using ApplicationDbContext db = CreateDb();
        (_, Client client, CompanyPriceOffer offer) = await SeedAsync(db, clientBalance: 10000m, profilePrice: 5000m);

        db.CompanyPriceOfferAcknowledgements.Add(new CompanyPriceOfferAcknowledgement
        {
            OfferId = offer.Id,
            ClientId = client.Id,
            Confirmed = true,
            ConfirmedByUserId = "user-1",
            SeenAtUtc = DateTime.UtcNow,
            JoinFinanceStatus = PriceOfferJoinFinanceStatus.Scheduled,
            JoinScheduledAtUtc = DateTime.UtcNow.AddDays(-1),
            ScheduledActivateOn = DateTime.Today.AddDays(-1),
            QuotedAmountDue = 5000m,
            QuotedCurrency = PricingCurrency.SYP_New,
            QuotedAtUtc = DateTime.UtcNow.AddDays(-1)
        });
        await db.SaveChangesAsync();

        Mock<IClientPortalSelfRenewOrchestrator> renew = new();
        CompanyPriceOfferAcknowledgement seededAck = await db.CompanyPriceOfferAcknowledgements.SingleAsync();
        renew.Setup(r => r.ExecuteAsync(It.IsAny<ClientPortalSelfRenewCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ClientPortalSelfRenewCommand cmd, CancellationToken _) =>
            {
                Assert.Equal(5000m, cmd.FixedAmountDue);
                Assert.Equal($"OFFERJOIN-{offer.Id}-{seededAck.Id}", cmd.ExactReferenceNumber);
                return ClientPortalSelfRenewOutcome.Success("ok", cmd.ExactReferenceNumber, cmd.FixedAmountDue);
            });

        Mock<IClientVipPolicyService> vip = new();
        // السعر الحالي تغيّر — يجب تجاهله لصالح اللقطة
        vip.Setup(v => v.ApplyMonthlyPriceAsync(It.IsAny<Client>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((9000m, 0m, 9000m));

        Mock<IClientMikroTikLifecycleService> lifecycle = new();
        ClientPriceOfferJoinService join = new(db, new ClientPriceOfferPortalService(db), renew.Object, vip.Object, lifecycle.Object);

        int activated = await join.ProcessScheduledJoinsAsync();
        Assert.Equal(1, activated);

        CompanyPriceOfferAcknowledgement ack = await db.CompanyPriceOfferAcknowledgements.SingleAsync();
        Assert.Equal(PriceOfferJoinFinanceStatus.Charged, ack.JoinFinanceStatus);
        Assert.NotNull(ack.JoinedAtUtc);
        Assert.Equal(5000m, ack.QuotedAmountDue);
        renew.Verify(r => r.ExecuteAsync(It.IsAny<ClientPortalSelfRenewCommand>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Second_Activation_Is_Idempotent_When_Payment_Reference_Exists()
    {
        await using ApplicationDbContext db = CreateDb();
        (_, Client client, CompanyPriceOffer offer) = await SeedAsync(db, clientBalance: 10000m, profilePrice: 5000m);

        CompanyPriceOfferAcknowledgement ack = new()
        {
            OfferId = offer.Id,
            ClientId = client.Id,
            Confirmed = true,
            ConfirmedByUserId = "user-1",
            SeenAtUtc = DateTime.UtcNow,
            JoinFinanceStatus = PriceOfferJoinFinanceStatus.Scheduled,
            JoinScheduledAtUtc = DateTime.UtcNow.AddHours(-2),
            ScheduledActivateOn = DateTime.Today.AddDays(-1),
            QuotedAmountDue = 5000m,
            QuotedCurrency = PricingCurrency.SYP_New,
            QuotedAtUtc = DateTime.UtcNow.AddHours(-2)
        };
        db.CompanyPriceOfferAcknowledgements.Add(ack);
        await db.SaveChangesAsync();

        string paymentRef = $"OFFERJOIN-{offer.Id}-{ack.Id}";
        db.PaymentTransactions.Add(new PaymentTransaction
        {
            ClientId = client.Id,
            NetworkId = client.NetworkId,
            PaymentDate = DateTime.Now,
            ReceivedByUserId = "user-1",
            OperationType = "OfferJoin",
            ReferenceNumber = paymentRef,
            Notes = "prior",
            Amount = 5000m,
            PaymentAmount = 5000m,
            AccountAmount = 5000m,
            AccountCurrency = PricingCurrency.SYP_New,
            PaymentCurrency = PricingCurrency.SYP_New
        });
        await db.SaveChangesAsync();

        Mock<IClientPortalSelfRenewOrchestrator> renew = new();
        Mock<IClientVipPolicyService> vip = new();
        vip.Setup(v => v.ApplyMonthlyPriceAsync(It.IsAny<Client>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((5000m, 0m, 5000m));

        ClientPriceOfferJoinService join = new(
            db,
            new ClientPriceOfferPortalService(db),
            renew.Object,
            vip.Object,
            new Mock<IClientMikroTikLifecycleService>().Object);

        int activated = await join.ProcessScheduledJoinsAsync();
        Assert.Equal(1, activated);
        renew.Verify(r => r.ExecuteAsync(It.IsAny<ClientPortalSelfRenewCommand>(), It.IsAny<CancellationToken>()), Times.Never);

        CompanyPriceOfferAcknowledgement updated = await db.CompanyPriceOfferAcknowledgements.SingleAsync();
        Assert.Equal(PriceOfferJoinFinanceStatus.Charged, updated.JoinFinanceStatus);
        Assert.Equal(paymentRef, updated.JoinPaymentReference);
    }

    [Fact]
    public async Task Client_Can_Cancel_Unpaid_Schedule_But_Not_Charged()
    {
        await using ApplicationDbContext db = CreateDb();
        (_, Client client, CompanyPriceOffer offer) = await SeedAsync(db, clientBalance: 0m, profilePrice: 5000m);
        offer.UnifiedPriceSyp = 4000m;
        await db.SaveChangesAsync();

        db.CompanyPriceOfferAcknowledgements.Add(new CompanyPriceOfferAcknowledgement
        {
            OfferId = offer.Id,
            ClientId = client.Id,
            Confirmed = true,
            ConfirmedByUserId = "user-1",
            JoinFinanceStatus = PriceOfferJoinFinanceStatus.Scheduled,
            JoinScheduledAtUtc = DateTime.UtcNow,
            ScheduledActivateOn = DateTime.Today.AddDays(3),
            QuotedAmountDue = 4000m
        });
        await db.SaveChangesAsync();

        ClientPriceOfferJoinService join = new(
            db,
            new ClientPriceOfferPortalService(db),
            new Mock<IClientPortalSelfRenewOrchestrator>().Object,
            new Mock<IClientVipPolicyService>().Object,
            new Mock<IClientMikroTikLifecycleService>().Object);

        ClientPriceOfferJoinResult cancel = await join.CancelScheduledJoinAsync(client.Id, offer.Id, "user-1");
        Assert.True(cancel.Ok);
        CompanyPriceOfferAcknowledgement ack = await db.CompanyPriceOfferAcknowledgements.SingleAsync();
        Assert.Equal(PriceOfferJoinFinanceStatus.Cancelled, ack.JoinFinanceStatus);

        ack.JoinFinanceStatus = PriceOfferJoinFinanceStatus.Charged;
        ack.JoinedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync();
        ClientPriceOfferJoinResult blocked = await join.CancelScheduledJoinAsync(client.Id, offer.Id, "user-1");
        Assert.False(blocked.Ok);
    }

    [Fact]
    public async Task Join_Uses_UnifiedPrice_Not_Current_Profile_Price()
    {
        await using ApplicationDbContext db = CreateDb();
        (_, Client client, CompanyPriceOffer offer) = await SeedAsync(db, clientBalance: 100m, profilePrice: 5000m);
        offer.UnifiedPriceSyp = 4000m;
        offer.ActionMode = CompanyPriceOfferPrimaryAction.ProfilePrice;
        await db.SaveChangesAsync();

        Mock<IClientPortalSelfRenewOrchestrator> renew = new();
        Mock<IClientVipPolicyService> vip = new();
        vip.Setup(v => v.ApplyMonthlyPriceAsync(It.IsAny<Client>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((5000m, 0m, 5000m));

        ClientPriceOfferJoinService join = new(
            db,
            new ClientPriceOfferPortalService(db),
            renew.Object,
            vip.Object,
            new Mock<IClientMikroTikLifecycleService>().Object);

        db.CompanyPriceOfferAcknowledgements.Add(new CompanyPriceOfferAcknowledgement
        {
            OfferId = offer.Id,
            ClientId = client.Id,
            Confirmed = true,
            ConfirmedByUserId = "user-1",
            SeenAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        ClientPriceOfferJoinResult result = await join.JoinAsync(client.Id, offer.Id, "user-1");
        Assert.True(result.Ok);
        Assert.True(result.Scheduled);

        CompanyPriceOfferAcknowledgement ack = await db.CompanyPriceOfferAcknowledgements.SingleAsync();
        Assert.Equal(4000m, ack.QuotedAmountDue);
        renew.Verify(r => r.ExecuteAsync(It.IsAny<ClientPortalSelfRenewCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetDetail_Corrects_Wrong_Scheduled_Quote_To_Offer_Price()
    {
        await using ApplicationDbContext db = CreateDb();
        (_, Client client, CompanyPriceOffer offer) = await SeedAsync(db, clientBalance: 0m, profilePrice: 5000m);
        offer.UnifiedPriceSyp = 4000m;
        await db.SaveChangesAsync();

        db.CompanyPriceOfferAcknowledgements.Add(new CompanyPriceOfferAcknowledgement
        {
            OfferId = offer.Id,
            ClientId = client.Id,
            Confirmed = true,
            ConfirmedByUserId = "user-1",
            JoinFinanceStatus = PriceOfferJoinFinanceStatus.Scheduled,
            JoinScheduledAtUtc = DateTime.UtcNow.AddHours(-2),
            ScheduledActivateOn = DateTime.Today.AddDays(5),
            QuotedAmountDue = 5000m,
            QuotedCurrency = PricingCurrency.SYP_New,
            QuotedAtUtc = DateTime.UtcNow.AddHours(-2)
        });
        await db.SaveChangesAsync();

        Mock<IClientVipPolicyService> vip = new();
        vip.Setup(v => v.ApplyMonthlyPriceAsync(It.IsAny<Client>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((5000m, 0m, 5000m));

        ClientPriceOfferJoinService join = new(
            db,
            new ClientPriceOfferPortalService(db),
            new Mock<IClientPortalSelfRenewOrchestrator>().Object,
            vip.Object,
            new Mock<IClientMikroTikLifecycleService>().Object);

        ClientPriceOfferDetailPage? page = await join.GetDetailAsync(client, offer.Id);
        Assert.NotNull(page);
        Assert.Equal(4000m, page!.QuotedAmountDue);
        Assert.Equal(4000m, page.AmountDue);

        CompanyPriceOfferAcknowledgement ack = await db.CompanyPriceOfferAcknowledgements.SingleAsync();
        Assert.Equal(4000m, ack.QuotedAmountDue);
        Assert.Equal(PriceOfferJoinFinanceStatus.Scheduled, ack.JoinFinanceStatus);
    }

    [Fact]
    public async Task CollectionPoint_Renewal_Fulfills_Scheduled_Join_Without_Wallet_Debit()
    {
        await using ApplicationDbContext db = CreateDb();
        (_, Client client, CompanyPriceOffer offer) = await SeedAsync(db, clientBalance: 50m, profilePrice: 5000m);

        db.CompanyPriceOfferAcknowledgements.Add(new CompanyPriceOfferAcknowledgement
        {
            OfferId = offer.Id,
            ClientId = client.Id,
            Confirmed = true,
            ConfirmedByUserId = "user-1",
            JoinFinanceStatus = PriceOfferJoinFinanceStatus.Scheduled,
            JoinScheduledAtUtc = DateTime.UtcNow.AddHours(-3),
            ScheduledActivateOn = DateTime.Today.AddDays(-1),
            QuotedAmountDue = 5000m,
            QuotedCurrency = PricingCurrency.SYP_New,
            QuotedAtUtc = DateTime.UtcNow.AddHours(-3)
        });
        await db.SaveChangesAsync();

        Mock<IClientPortalSelfRenewOrchestrator> renew = new();
        Mock<IClientVipPolicyService> vip = new();
        vip.Setup(v => v.ApplyMonthlyPriceAsync(It.IsAny<Client>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((5000m, 0m, 5000m));

        ClientPriceOfferJoinService join = new(
            db,
            new ClientPriceOfferPortalService(db),
            renew.Object,
            vip.Object,
            new Mock<IClientMikroTikLifecycleService>().Object);

        ClientPriceOfferCollectionPointFulfillResult fulfill =
            await join.FulfillViaCollectionPointRenewalAsync(client.Id, "REN-CP-TEST-001");

        Assert.True(fulfill.Fulfilled);
        Assert.Contains("عرض الشركة", fulfill.NoticeMessageAr);
        CompanyPriceOfferAcknowledgement ack = await db.CompanyPriceOfferAcknowledgements.SingleAsync();
        Assert.Equal(PriceOfferJoinFinanceStatus.Charged, ack.JoinFinanceStatus);
        Assert.Equal("REN-CP-TEST-001", ack.JoinPaymentReference);
        Assert.NotNull(ack.JoinedAtUtc);
        Assert.Equal(50m, client.Balance);
        renew.Verify(r => r.ExecuteAsync(It.IsAny<ClientPortalSelfRenewCommand>(), It.IsAny<CancellationToken>()), Times.Never);

        ClientPriceOfferEnrollmentNotice? notice = await join.GetActiveEnrollmentAsync(client.Id);
        Assert.NotNull(notice);
        Assert.True(notice!.IsJoined);
        Assert.Equal("منضم لعرض الشركة", notice.StatusLabelAr);
    }

    [Fact]
    public async Task Closed_Offer_Cancels_Schedule_Without_Charge()
    {
        await using ApplicationDbContext db = CreateDb();
        (_, Client client, CompanyPriceOffer offer) = await SeedAsync(db, clientBalance: 10000m, profilePrice: 5000m);
        offer.Status = CompanyPriceOfferStatus.Closed;
        await db.SaveChangesAsync();

        db.CompanyPriceOfferAcknowledgements.Add(new CompanyPriceOfferAcknowledgement
        {
            OfferId = offer.Id,
            ClientId = client.Id,
            Confirmed = true,
            ConfirmedByUserId = "user-1",
            JoinFinanceStatus = PriceOfferJoinFinanceStatus.Scheduled,
            JoinScheduledAtUtc = DateTime.UtcNow.AddDays(-1),
            ScheduledActivateOn = DateTime.Today.AddDays(-1),
            QuotedAmountDue = 5000m
        });
        await db.SaveChangesAsync();

        Mock<IClientPortalSelfRenewOrchestrator> renew = new();
        ClientPriceOfferJoinService join = new(
            db,
            new ClientPriceOfferPortalService(db),
            renew.Object,
            new Mock<IClientVipPolicyService>().Object,
            new Mock<IClientMikroTikLifecycleService>().Object);

        int activated = await join.ProcessScheduledJoinsAsync();
        Assert.Equal(0, activated);

        CompanyPriceOfferAcknowledgement ack = await db.CompanyPriceOfferAcknowledgements.SingleAsync();
        Assert.Equal(PriceOfferJoinFinanceStatus.Cancelled, ack.JoinFinanceStatus);
        Assert.Null(ack.JoinedAtUtc);
        renew.Verify(r => r.ExecuteAsync(It.IsAny<ClientPortalSelfRenewCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }

    private static async Task<(Network Company, Client Client, CompanyPriceOffer Offer)> SeedAsync(
        ApplicationDbContext db,
        decimal clientBalance,
        decimal profilePrice)
    {
        Network company = new() { Name = "Co" };
        db.Networks.Add(company);
        await db.SaveChangesAsync();

        Profile profile = new()
        {
            Name = "P1",
            NetworkId = company.Id,
            Price = profilePrice,
            VATPercentage = 0m
        };
        db.Profiles.Add(profile);
        await db.SaveChangesAsync();

        Client client = new()
        {
            Name = "C1",
            NetworkId = company.Id,
            ProfileId = profile.Id,
            Balance = clientBalance,
            AccountCurrency = PricingCurrency.SYP_New,
            IsActive = true,
            UserName = "c1",
            Password = "x",
            PhoneNumber = "0900000000",
            SID = "SID-1"
        };
        db.Clients.Add(client);

        CompanyPriceOffer offer = new()
        {
            CompanyNetworkId = company.Id,
            ScopeNetworkId = company.Id,
            Scenario = CompanyPriceOfferScenario.UnifiedPrice,
            Title = "عرض اختبار",
            Status = CompanyPriceOfferStatus.Active,
            ActionMode = CompanyPriceOfferPrimaryAction.ProfilePrice,
            StartsOn = DateTime.Today.AddDays(-1),
            EndsOn = DateTime.Today.AddDays(10),
            ApplyToAllClients = true,
            CreatedByUserId = "admin",
            CreatedAtUtc = DateTime.UtcNow,
            AppliedAtUtc = DateTime.UtcNow
        };
        db.CompanyPriceOffers.Add(offer);
        await db.SaveChangesAsync();
        return (company, client, offer);
    }
}
