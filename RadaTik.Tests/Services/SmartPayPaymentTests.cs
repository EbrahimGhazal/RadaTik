using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Moq;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Models.Business;
using RadaTik.Helpers;
using RadaTik.Services;
using RadaTik.Services.Clients;
using RadaTik.Services.Payments;
using RadaTik.Services.Payments.Channels;
using RadaTik.Services.Payments.Settlement;
using Xunit;

namespace RadaTik.Tests.Services;

public class SmartPayPaymentTests
{
    [Fact]
    public async Task CreateIntent_Binds_Logged_In_Client_Not_Payer_Account()
    {
        await using ApplicationDbContext db = CreateDb();
        (Network company, Client client) = await SeedCompanyClientAsync(db, enabled: true);

        ClientPaymentIntentService svc = CreateIntentService(db);
        SmartPayServiceResult result = await svc.CreateIntentAsync(new CreateSmartPayIntentCommand
        {
            Client = client,
            NetworkId = company.Id,
            CreatedByUserId = "user-client-1",
            Amount = 999999m, // يُتجاهل — المبلغ = دورة واحدة
            RecipientTarget = ClientWalletTopUpRecipientTarget.CompanyManager
        });

        Assert.True(result.Success);
        ClientPaymentIntent intent = await db.ClientPaymentIntents.SingleAsync();
        Assert.Equal(client.Id, intent.ClientId);
        string expectedCode = SmartPaySubscriberCode.Build(company.Id, client.PhoneNumber, client.Id);
        Assert.Equal(expectedCode, intent.PublicCode);
        Assert.True(intent.PublicCode.All(char.IsDigit));
        Assert.Equal(50000m, intent.ExpectedAmount);
        Assert.Equal(ClientPaymentIntentPurpose.AutoAllocate, intent.Purpose);
        Assert.Equal(ClientPaymentIntentStatus.PendingCheckout, intent.Status);
        Assert.Null(intent.ProviderTxnId);
    }

    [Fact]
    public async Task WalletTopUp_Uses_Free_Amount_And_WalletTopUp_Purpose()
    {
        await using ApplicationDbContext db = CreateDb();
        (Network company, Client client) = await SeedCompanyClientAsync(db, enabled: true);
        ClientPaymentIntentService svc = CreateIntentService(db);

        SmartPayServiceResult result = await svc.CreateIntentAsync(new CreateSmartPayIntentCommand
        {
            Client = client,
            NetworkId = company.Id,
            CreatedByUserId = "u1",
            Amount = 12500.55m,
            Flow = SmartPayFlow.WalletTopUp,
            RecipientTarget = ClientWalletTopUpRecipientTarget.CompanyManager
        });

        Assert.True(result.Success);
        ClientPaymentIntent intent = await db.ClientPaymentIntents.SingleAsync();
        Assert.Equal(12500.55m, intent.ExpectedAmount);
        Assert.Equal(ClientPaymentIntentPurpose.WalletTopUp, intent.Purpose);
        Assert.Equal(
            SmartPaySubscriberCode.Build(company.Id, client.PhoneNumber, client.Id),
            intent.PublicCode);
    }

    [Fact]
    public async Task WalletTopUp_Does_Not_Reuse_Subscription_Intent()
    {
        await using ApplicationDbContext db = CreateDb();
        (Network company, Client client) = await SeedCompanyClientAsync(db, enabled: true);
        ClientPaymentIntentService svc = CreateIntentService(db);

        SmartPayServiceResult sub = await svc.CreateIntentAsync(new CreateSmartPayIntentCommand
        {
            Client = client,
            NetworkId = company.Id,
            CreatedByUserId = "u1",
            Amount = 1m,
            Flow = SmartPayFlow.Subscription,
            RecipientTarget = ClientWalletTopUpRecipientTarget.CompanyManager
        });
        SmartPayServiceResult wallet = await svc.CreateIntentAsync(new CreateSmartPayIntentCommand
        {
            Client = client,
            NetworkId = company.Id,
            CreatedByUserId = "u1",
            Amount = 9000m,
            Flow = SmartPayFlow.WalletTopUp,
            RecipientTarget = ClientWalletTopUpRecipientTarget.CompanyManager
        });

        Assert.True(sub.Success);
        Assert.True(wallet.Success);
        Assert.NotEqual(sub.IntentId, wallet.IntentId);
        Assert.Equal(2, await db.ClientPaymentIntents.CountAsync());

        SmartPayCheckoutViewModel form = await svc.BuildCheckoutFormAsync(client, company.Id);
        Assert.Equal(sub.IntentId, form.OpenSubscriptionIntentId);
        Assert.Equal(wallet.IntentId, form.OpenWalletTopUpIntentId);
    }

    [Fact]
    public async Task Approve_WalletTopUp_Credits_Wallet_Without_Renew()
    {
        await using ApplicationDbContext db = CreateDb();
        (Network company, Client client) = await SeedCompanyClientAsync(db, enabled: true, profilePrice: 50000m);
        client.Balance = 1000m;
        await db.SaveChangesAsync();

        ClientPaymentIntent intent = new()
        {
            PublicCode = SmartPaySubscriberCode.Build(company.Id, client.PhoneNumber, client.Id),
            ClientId = client.Id,
            NetworkId = company.Id,
            RecipientTarget = ClientWalletTopUpRecipientTarget.CompanyManager,
            ExpectedAmount = 15000m,
            Currency = PricingCurrency.SYP_New,
            Purpose = ClientPaymentIntentPurpose.WalletTopUp,
            Status = ClientPaymentIntentStatus.AwaitingReview,
            Provider = ClientPaymentProvider.ShamCash,
            ProviderTxnId = "SC-WALLET-15",
            ReceiptImagePath = "/uploads/receipts/w.png",
            IdempotencyKey = Guid.NewGuid().ToString("N"),
            CreatedAt = DateTime.Now,
            ExpiresAt = DateTime.Now.AddHours(1),
            CreatedByUserId = "client-user",
            ProofSubmittedAt = DateTime.Now
        };
        db.ClientPaymentIntents.Add(intent);
        await db.SaveChangesAsync();

        Mock<IClientPortalSelfRenewOrchestrator> renew = new();
        Mock<IRequestNotificationService> notify = new();
        PaymentSettlementService settlement = CreateSettlementService(db, renew.Object, notify.Object);

        SmartPaySettlementResult result = await settlement.ApproveAsync(
            intent.Id,
            "admin-1",
            ClientWalletTopUpRecipientTarget.CompanyManager,
            null,
            confirmedAmount: 15000m);

        Assert.True(result.Success);
        Assert.Equal(0, result.CyclesApplied);
        Assert.Equal(0m, result.AllocatedToSubscription);
        Assert.Equal(16000m, result.AllocatedToWallet);

        Client updated = await db.Clients.SingleAsync(c => c.Id == client.Id);
        Assert.Equal(16000m, updated.Balance);
        ClientPaymentIntent settled = await db.ClientPaymentIntents.SingleAsync();
        Assert.Equal(15000m, settled.ConfirmedAmount);
        renew.Verify(
            r => r.ExecuteAsync(It.IsAny<ClientPortalSelfRenewCommand>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Approve_Without_ConfirmedAmount_Fails()
    {
        await using ApplicationDbContext db = CreateDb();
        (Network company, Client client) = await SeedCompanyClientAsync(db, enabled: true);
        ClientPaymentIntent intent = await SeedAwaitingIntentAsync(db, company, client, 20000m, ClientPaymentIntentPurpose.WalletTopUp, "SC-NONE");

        PaymentSettlementService settlement = CreateSettlementService(
            db, Mock.Of<IClientPortalSelfRenewOrchestrator>(), Mock.Of<IRequestNotificationService>());

        SmartPaySettlementResult result = await settlement.ApproveAsync(
            intent.Id,
            "admin-1",
            ClientWalletTopUpRecipientTarget.CompanyManager,
            null,
            confirmedAmount: null);

        Assert.False(result.Success);
        Assert.Contains("المبلغ المستلم", result.ErrorMessage);
        Assert.Equal(ClientPaymentIntentStatus.AwaitingReview,
            (await db.ClientPaymentIntents.SingleAsync()).Status);
    }

    [Fact]
    public async Task Approve_Lower_ConfirmedAmount_Credits_Actual_Only()
    {
        await using ApplicationDbContext db = CreateDb();
        (Network company, Client client) = await SeedCompanyClientAsync(db, enabled: true);
        client.Balance = 0m;
        await db.SaveChangesAsync();
        ClientPaymentIntent intent = await SeedAwaitingIntentAsync(
            db, company, client, 50000m, ClientPaymentIntentPurpose.WalletTopUp, "SC-LOW");

        PaymentSettlementService settlement = CreateSettlementService(
            db, Mock.Of<IClientPortalSelfRenewOrchestrator>(), Mock.Of<IRequestNotificationService>());

        SmartPaySettlementResult result = await settlement.ApproveAsync(
            intent.Id,
            "admin-1",
            ClientWalletTopUpRecipientTarget.CompanyManager,
            null,
            confirmedAmount: 30000m);

        Assert.True(result.Success);
        Client updated = await db.Clients.SingleAsync(c => c.Id == client.Id);
        Assert.Equal(30000m, updated.Balance);
        ClientPaymentIntent settled = await db.ClientPaymentIntents.SingleAsync();
        Assert.Equal(30000m, settled.ConfirmedAmount);
        Assert.Contains("متوقع", settled.AdminNotes);
        Assert.Contains("مستلم", settled.AdminNotes);
    }

    [Fact]
    public async Task Approve_Higher_ConfirmedAmount_Leaves_Surplus_In_Wallet()
    {
        await using ApplicationDbContext db = CreateDb();
        (Network company, Client client) = await SeedCompanyClientAsync(db, enabled: true, profilePrice: 50000m);
        client.Balance = 0m;
        client.AccountExpirationDate = DateTime.Now.AddDays(-1);
        await db.SaveChangesAsync();

        ClientPaymentIntent intent = await SeedAwaitingIntentAsync(
            db, company, client, 50000m, ClientPaymentIntentPurpose.AutoAllocate, "SC-HIGH");

        Mock<IClientPortalSelfRenewOrchestrator> renew = new();
        renew.Setup(r => r.ExecuteAsync(It.IsAny<ClientPortalSelfRenewCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ClientPortalSelfRenewCommand cmd, CancellationToken _) =>
            {
                Client c = db.Clients.First(x => x.Id == cmd.ClientId);
                if (c.Balance < 50000m)
                {
                    return ClientPortalSelfRenewOutcome.Fail(
                        ClientPortalSelfRenewStatus.InsufficientBalance, "insufficient");
                }

                c.Balance -= 50000m;
                c.AccountExpirationDate = (c.AccountExpirationDate ?? DateTime.Now).AddMonths(1);
                c.LastRenewalDate = DateTime.Now.Date;
                db.SaveChanges();
                return ClientPortalSelfRenewOutcome.Success("ok", cmd.ExactReferenceNumber, 50000m, true, true);
            });

        PaymentSettlementService settlement = CreateSettlementService(
            db, renew.Object, Mock.Of<IRequestNotificationService>());

        SmartPaySettlementResult result = await settlement.ApproveAsync(
            intent.Id,
            "admin-1",
            ClientWalletTopUpRecipientTarget.CompanyManager,
            null,
            confirmedAmount: 70000m);

        Assert.True(result.Success);
        Assert.Equal(1, result.CyclesApplied);
        Assert.Equal(20000m, result.AllocatedToWallet);
        Assert.Equal(70000m, (await db.ClientPaymentIntents.SingleAsync()).ConfirmedAmount);
    }

    [Fact]
    public async Task Approve_Excessive_Amount_Without_Note_Fails()
    {
        await using ApplicationDbContext db = CreateDb();
        (Network company, Client client) = await SeedCompanyClientAsync(db, enabled: true);
        ClientPaymentIntent intent = await SeedAwaitingIntentAsync(
            db, company, client, 10000m, ClientPaymentIntentPurpose.WalletTopUp, "SC-CAP");

        PaymentSettlementService settlement = CreateSettlementService(
            db, Mock.Of<IClientPortalSelfRenewOrchestrator>(), Mock.Of<IRequestNotificationService>());

        SmartPaySettlementResult result = await settlement.ApproveAsync(
            intent.Id,
            "admin-1",
            ClientWalletTopUpRecipientTarget.CompanyManager,
            null,
            confirmedAmount: 40000m,
            adminNotes: null);

        Assert.False(result.Success);
        Assert.Contains("3", result.ErrorMessage);
    }

    [Fact]
    public void AmountRules_Tolerance_And_Note_Merge()
    {
        Assert.True(SmartPayAmountRules.IsWithinTolerance(10000m, 10050m));
        Assert.False(SmartPayAmountRules.IsWithinTolerance(10000m, 10200m));
        Assert.Equal(
            "ملاحظة | متوقع 10,000 / مستلم 12,000",
            SmartPayAmountRules.MergeAdminNotes("ملاحظة", SmartPayAmountRules.BuildDifferenceNote(10000m, 12000m)));
    }

    [Fact]
    public async Task CreateIntent_Reuses_Open_Intent_With_Locked_Cycle_Amount()
    {
        await using ApplicationDbContext db = CreateDb();
        (Network company, Client client) = await SeedCompanyClientAsync(db, enabled: true);
        ClientPaymentIntentService svc = CreateIntentService(db);

        SmartPayServiceResult first = await svc.CreateIntentAsync(new CreateSmartPayIntentCommand
        {
            Client = client,
            NetworkId = company.Id,
            CreatedByUserId = "u1",
            Amount = 1m,
            RecipientTarget = ClientWalletTopUpRecipientTarget.CompanyManager
        });
        SmartPayServiceResult second = await svc.CreateIntentAsync(new CreateSmartPayIntentCommand
        {
            Client = client,
            NetworkId = company.Id,
            CreatedByUserId = "u1",
            Amount = 1m,
            RecipientTarget = ClientWalletTopUpRecipientTarget.CompanyManager
        });

        Assert.True(first.Success);
        Assert.True(second.Success);
        Assert.Equal(first.IntentId, second.IntentId);
        Assert.Equal(1, await db.ClientPaymentIntents.CountAsync());
        Assert.Equal(50000m, (await db.ClientPaymentIntents.SingleAsync()).ExpectedAmount);
    }

    [Fact]
    public async Task Feature_Disabled_Hides_Create()
    {
        await using ApplicationDbContext db = CreateDb();
        (Network company, Client client) = await SeedCompanyClientAsync(db, enabled: false);

        ClientPaymentIntentService svc = CreateIntentService(db);
        Assert.False(await svc.IsEnabledForClientNetworkAsync(company.Id));

        SmartPayServiceResult result = await svc.CreateIntentAsync(new CreateSmartPayIntentCommand
        {
            Client = client,
            NetworkId = company.Id,
            CreatedByUserId = "user-client-1",
            Amount = 1000m,
            RecipientTarget = ClientWalletTopUpRecipientTarget.CompanyManager
        });

        Assert.False(result.Success);
        Assert.Equal(0, await db.ClientPaymentIntents.CountAsync());
    }

    [Fact]
    public async Task Duplicate_ProviderTxnId_Is_Rejected_On_Proof()
    {
        await using ApplicationDbContext db = CreateDb();
        (Network company, Client client) = await SeedCompanyClientAsync(db, enabled: true);
        ClientPaymentIntentService svc = CreateIntentService(db);

        string code = SmartPaySubscriberCode.Build(company.Id, client.PhoneNumber, client.Id);
        ClientPaymentIntent intent1 = new()
        {
            PublicCode = code,
            ClientId = client.Id,
            NetworkId = company.Id,
            RecipientTarget = ClientWalletTopUpRecipientTarget.CompanyManager,
            ExpectedAmount = 50000m,
            Currency = PricingCurrency.SYP_New,
            Purpose = ClientPaymentIntentPurpose.AutoAllocate,
            Status = ClientPaymentIntentStatus.PendingCheckout,
            Provider = ClientPaymentProvider.ShamCash,
            IdempotencyKey = Guid.NewGuid().ToString("N"),
            CreatedAt = DateTime.Now,
            ExpiresAt = DateTime.Now.AddHours(1),
            CreatedByUserId = "u1"
        };
        ClientPaymentIntent intent2 = new()
        {
            PublicCode = code,
            ClientId = client.Id,
            NetworkId = company.Id,
            RecipientTarget = ClientWalletTopUpRecipientTarget.CompanyManager,
            ExpectedAmount = 50000m,
            Currency = PricingCurrency.SYP_New,
            Purpose = ClientPaymentIntentPurpose.AutoAllocate,
            Status = ClientPaymentIntentStatus.PendingCheckout,
            Provider = ClientPaymentProvider.ShamCash,
            IdempotencyKey = Guid.NewGuid().ToString("N"),
            CreatedAt = DateTime.Now,
            ExpiresAt = DateTime.Now.AddHours(1),
            CreatedByUserId = "u1"
        };
        db.ClientPaymentIntents.AddRange(intent1, intent2);
        await db.SaveChangesAsync();

        IFormFile receipt = CreateTinyPng();
        SmartPayServiceResult proof1 = await svc.SubmitProofAsync(new SubmitSmartPayProofCommand
        {
            IntentId = intent1.Id,
            ClientId = client.Id,
            ProviderTxnId = "SC-DUP-001",
            ReceiptImage = receipt,
            WebRootPath = Path.GetTempPath()
        });
        Assert.True(proof1.Success);

        SmartPayServiceResult proof2 = await svc.SubmitProofAsync(new SubmitSmartPayProofCommand
        {
            IntentId = intent2.Id,
            ClientId = client.Id,
            ProviderTxnId = "SC-DUP-001",
            ReceiptImage = CreateTinyPng(),
            WebRootPath = Path.GetTempPath()
        });
        Assert.False(proof2.Success);
        Assert.Contains(proof2.FieldErrors.Values, v => v.Contains("مستخدم مسبقاً"));
    }

    [Fact]
    public void SubscriberCode_Is_Digits_Only_Company_Plus_Phone()
    {
        Assert.Equal("1090000000199", SmartPaySubscriberCode.Build(1, "0900000001", 99));
        Assert.Equal("1090000000199", SmartPaySubscriberCode.Build(1, "+963900000001", 99));
        Assert.Equal("2090000000199", SmartPaySubscriberCode.Build(2, "900000001", 99));
        Assert.Equal("1000123", SmartPaySubscriberCode.Build(1, null, 123));
        Assert.True(SmartPaySubscriberCode.Build(12, "0944-123-456", 1).All(char.IsDigit));
        Assert.NotEqual(
            SmartPaySubscriberCode.Build(1, "0900000001", 10),
            SmartPaySubscriberCode.Build(1, "0900000001", 11));
    }

    [Fact]
    public async Task Approve_AutoAllocate_One_And_Half_Cycle_Leaves_Remainder()
    {
        await using ApplicationDbContext db = CreateDb();
        (Network company, Client client) = await SeedCompanyClientAsync(db, enabled: true, profilePrice: 50000m);
        client.Balance = 0m;
        client.AccountExpirationDate = DateTime.Now.AddDays(-2);
        client.IsActive = false;
        await db.SaveChangesAsync();

        ClientPaymentIntent intent = new()
        {
            PublicCode = "RT-TEST01",
            ClientId = client.Id,
            NetworkId = company.Id,
            RecipientTarget = ClientWalletTopUpRecipientTarget.CompanyManager,
            ExpectedAmount = 75000m,
            Currency = PricingCurrency.SYP_New,
            Purpose = ClientPaymentIntentPurpose.AutoAllocate,
            Status = ClientPaymentIntentStatus.AwaitingReview,
            Provider = ClientPaymentProvider.ShamCash,
            ProviderTxnId = "SC-ALLOC-75",
            ReceiptImagePath = "/uploads/receipts/x.png",
            IdempotencyKey = Guid.NewGuid().ToString("N"),
            CreatedAt = DateTime.Now,
            ExpiresAt = DateTime.Now.AddHours(1),
            CreatedByUserId = "client-user",
            ProofSubmittedAt = DateTime.Now
        };
        db.ClientPaymentIntents.Add(intent);
        await db.SaveChangesAsync();

        Mock<IClientPortalSelfRenewOrchestrator> renew = new();
        decimal remainingAfterCredit = 75000m;
        renew.Setup(r => r.ExecuteAsync(It.IsAny<ClientPortalSelfRenewCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ClientPortalSelfRenewCommand cmd, CancellationToken _) =>
            {
                Client c = db.Clients.First(x => x.Id == cmd.ClientId);
                if (c.Balance < 50000m)
                {
                    return ClientPortalSelfRenewOutcome.Fail(
                        ClientPortalSelfRenewStatus.InsufficientBalance,
                        "insufficient");
                }

                c.Balance -= 50000m;
                remainingAfterCredit = c.Balance;
                c.AccountExpirationDate = (c.AccountExpirationDate ?? DateTime.Now).AddMonths(1);
                c.LastRenewalDate = DateTime.Now.Date;
                c.IsActive = true;
                db.SaveChanges();
                return ClientPortalSelfRenewOutcome.Success(
                    "ok",
                    cmd.ExactReferenceNumber,
                    50000m,
                    mikroTikSynced: true,
                    renewedThisMonth: true);
            });

        Mock<IRequestNotificationService> notify = new();
        PaymentSettlementService settlement = CreateSettlementService(db, renew.Object, notify.Object);

        SmartPaySettlementResult result = await settlement.ApproveAsync(
            intent.Id,
            "admin-1",
            ClientWalletTopUpRecipientTarget.CompanyManager,
            null,
            confirmedAmount: intent.ExpectedAmount);

        Assert.True(result.Success);
        Assert.Equal(1, result.CyclesApplied);
        Assert.Equal(50000m, result.AllocatedToSubscription);
        Assert.Equal(25000m, result.AllocatedToWallet);
        Assert.Equal(25000m, remainingAfterCredit);

        ClientPaymentIntent settled = await db.ClientPaymentIntents.SingleAsync();
        Assert.Equal(ClientPaymentIntentStatus.Settled, settled.Status);
        Assert.Equal(1, settled.CyclesApplied);
        Assert.Equal(intent.ExpectedAmount, settled.ConfirmedAmount);

        // اعتماد ثانٍ لنفس الطلب يجب أن يكون Idempotent
        SmartPaySettlementResult again = await settlement.ApproveAsync(
            intent.Id,
            "admin-1",
            ClientWalletTopUpRecipientTarget.CompanyManager,
            null,
            confirmedAmount: intent.ExpectedAmount);
        Assert.True(again.Success);
        Assert.Equal(1, again.CyclesApplied);
        renew.Verify(
            r => r.ExecuteAsync(
                It.Is<ClientPortalSelfRenewCommand>(c =>
                    c.OperationType == ClientRenewalMarkers.SmartPayRenewalOperationType),
                It.IsAny<CancellationToken>()),
            Times.AtMost(2));

        Client renewed = await db.Clients.SingleAsync(c => c.Id == client.Id);
        Assert.True(ClientRenewalMarkers.IsRenewedThisMonth(renewed.LastRenewalDate));
    }

    [Fact]
    public void RenewedThisMonth_Uses_LastRenewalDate_Calendar_Month()
    {
        DateTime now = new(2026, 11, 26);
        Assert.True(ClientRenewalMarkers.IsRenewedThisMonth(new DateTime(2026, 11, 1), now));
        Assert.False(ClientRenewalMarkers.IsRenewedThisMonth(new DateTime(2026, 10, 31), now));
        Assert.False(ClientRenewalMarkers.IsRenewedThisMonth(null, now));
    }

    [Fact]
    public async Task Settings_Default_Off_And_AutoAllocate()
    {
        await using ApplicationDbContext db = CreateDb();
        Network company = new() { Name = "Co" };
        db.Networks.Add(company);
        await db.SaveChangesAsync();

        SmartPaySettingsService settings = new(db);
        SmartPayCompanyOptions options = await settings.GetOptionsForNetworkAsync(company.Id);
        Assert.False(options.Enabled);
        Assert.Equal(SmartPayAllocationPolicy.AutoAllocate, options.AllocationPolicy);

        await settings.SaveOptionsAsync(
            company.Id,
            enabled: true,
            SmartPayAllocationPolicy.WalletOnly,
            ttlMinutes: 90,
            overdueRenewalPolicy: RadaTik.Models.Business.OverdueRenewalPolicy.OneMonthOnly,
            updatedByUserId: "admin");

        SmartPayCompanyOptions saved = await settings.GetOrCreateOptionsAsync(company.Id);
        Assert.True(saved.Enabled);
        Assert.Equal(SmartPayAllocationPolicy.WalletOnly, saved.AllocationPolicy);
        Assert.Equal(90, saved.IntentTtlMinutes);
        Assert.Equal(RadaTik.Models.Business.OverdueRenewalPolicy.OneMonthOnly, saved.OverdueRenewalPolicy);
    }

    [Fact]
    public async Task Checkout_Prefills_One_Cycle_Price_Automatically()
    {
        await using ApplicationDbContext db = CreateDb();
        (Network company, Client client) = await SeedCompanyClientAsync(db, enabled: true, profilePrice: 40000m);
        client = await db.Clients.Include(c => c.Profile).FirstAsync(c => c.Id == client.Id);

        Mock<IClientVipPolicyService> vip = new();
        vip.Setup(v => v.ApplyMonthlyPriceAsync(It.IsAny<Client>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((40000m, 0m, 40000m));

        ClientPaymentIntentService svc = CreateIntentService(db, vip.Object);
        SmartPayCheckoutViewModel form = await svc.BuildCheckoutFormAsync(client, company.Id);

        Assert.True(form.HasValidSuggestedPrice);
        Assert.Equal(40000m, form.SuggestedCycleAmount);
        Assert.Equal(40000m, form.Amount);
        Assert.Equal(40000m, form.WalletTopUpAmount);
        Assert.Contains("دورة واحدة", form.SuggestedPriceNote);
        Assert.Equal(
            SmartPaySubscriberCode.Build(company.Id, client.PhoneNumber, client.Id),
            form.FixedPayCode);
        Assert.Null(form.OpenSubscriptionIntentId);
        Assert.Null(form.OpenWalletTopUpIntentId);
    }

    private static ClientPaymentIntentService CreateIntentService(
        ApplicationDbContext db,
        IClientVipPolicyService? vip = null)
    {
        Mock<IRequestNotificationService> notify = new();
        Mock<IClientVipPolicyService> vipMock = new();
        vipMock.Setup(v => v.ApplyMonthlyPriceAsync(It.IsAny<Client>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((50000m, 0m, 50000m));

        IPaymentChannelResolver channels = new PaymentChannelResolver(
            [new ShamCashManualPaymentChannel()]);

        return new ClientPaymentIntentService(
            db,
            new SmartPaySettingsService(db),
            channels,
            notify.Object,
            vip ?? vipMock.Object);
    }

    private static PaymentSettlementService CreateSettlementService(
        ApplicationDbContext db,
        IClientPortalSelfRenewOrchestrator renew,
        IRequestNotificationService notify) =>
        new(
            db,
            [
                new WalletDepositSettlementHandler(db),
                new AutoAllocateSettlementHandler(db, renew)
            ],
            notify);

    private static async Task<ClientPaymentIntent> SeedAwaitingIntentAsync(
        ApplicationDbContext db,
        Network company,
        Client client,
        decimal expectedAmount,
        ClientPaymentIntentPurpose purpose,
        string txnId)
    {
        ClientPaymentIntent intent = new()
        {
            PublicCode = SmartPaySubscriberCode.Build(company.Id, client.PhoneNumber, client.Id),
            ClientId = client.Id,
            NetworkId = company.Id,
            RecipientTarget = ClientWalletTopUpRecipientTarget.CompanyManager,
            ExpectedAmount = expectedAmount,
            Currency = PricingCurrency.SYP_New,
            Purpose = purpose,
            Status = ClientPaymentIntentStatus.AwaitingReview,
            Provider = ClientPaymentProvider.ShamCash,
            ProviderTxnId = txnId,
            ReceiptImagePath = "/uploads/receipts/t.png",
            IdempotencyKey = Guid.NewGuid().ToString("N"),
            CreatedAt = DateTime.Now,
            ExpiresAt = DateTime.Now.AddHours(1),
            CreatedByUserId = "client-user",
            ProofSubmittedAt = DateTime.Now
        };
        db.ClientPaymentIntents.Add(intent);
        await db.SaveChangesAsync();
        return intent;
    }

    private static async Task<(Network Company, Client Client)> SeedCompanyClientAsync(
        ApplicationDbContext db,
        bool enabled,
        decimal profilePrice = 50000m)
    {
        Network company = new() { Name = "Co" };
        db.Networks.Add(company);
        await db.SaveChangesAsync();

        db.CompanySettings.Add(new CompanySettings
        {
            CompanyNetworkId = company.Id,
            SmartPayEnabled = enabled,
            SmartPayAllocationPolicy = SmartPayAllocationPolicy.AutoAllocate,
            SmartIntentTtlMinutes = 60,
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        });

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
            Name = "Subscriber",
            NetworkId = company.Id,
            ProfileId = profile.Id,
            Balance = 0m,
            AccountCurrency = PricingCurrency.SYP_New,
            IsActive = true,
            UserName = "sub1",
            Password = "x",
            PhoneNumber = "0900000001",
            SID = "SID-SP-1"
        };
        db.Clients.Add(client);
        await db.SaveChangesAsync();
        return (company, client);
    }

    private static IFormFile CreateTinyPng()
    {
        // 1x1 PNG
        byte[] bytes =
        [
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
            0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01, 0x08, 0x02, 0x00, 0x00, 0x00, 0x90, 0x77, 0x53,
            0xDE, 0x00, 0x00, 0x00, 0x0C, 0x49, 0x44, 0x41, 0x54, 0x08, 0xD7, 0x63, 0xF8, 0xCF, 0xC0, 0x00,
            0x00, 0x00, 0x03, 0x00, 0x01, 0x00, 0x05, 0xFE, 0xD4, 0xEF, 0x00, 0x00, 0x00, 0x00, 0x49, 0x45,
            0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82
        ];
        MemoryStream stream = new(bytes);
        FormFile file = new(stream, 0, bytes.Length, "receiptImage", "receipt.png")
        {
            Headers = new HeaderDictionary(),
            ContentType = "image/png"
        };
        return file;
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(w => w.Ignore(
                Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new ApplicationDbContext(options);
    }
}
