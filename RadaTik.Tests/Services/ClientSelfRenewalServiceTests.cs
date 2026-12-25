using Microsoft.EntityFrameworkCore;
using Moq;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Models.Business;
using RadaTik.Services;
using RadaTik.Services.Clients;
using RadaTik.Services.MikroTik;
using RadaTik.Services.Payments;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class ClientSelfRenewalServiceTests
{
    [Fact]
    public async Task RenewFromWalletAsync_SufficientBalance_RenewsChargesAndWritesLedger()
    {
        await using ApplicationDbContext db = CreateDb();
        SeedClient(db, balance: 1000m, expiration: null);
        db.Users.Add(new ApplicationUser { Id = "actor-5", UserName = "self", ClientId = 5, NetworkId = 2 });
        await db.SaveChangesAsync();

        ClientSelfRenewalService sut = CreateSut(db, OverdueRenewalPolicy.OneMonthOnly, out Mock<IMikroTikPppoeUserService> mikroTik);
        ClientOperationOutcome outcome = await sut.RenewFromWalletAsync(5, "actor-5");

        Assert.True(outcome.IsSuccess);
        Client updated = (await db.Clients.Include(c => c.Profile).FirstAsync(c => c.Id == 5))!;
        Assert.Equal(900m, updated.Balance);
        Assert.True(updated.IsActive);
        Assert.Equal("مفعل", updated.ConnectionStatus);
        Assert.Equal(1, await db.PaymentTransactions.CountAsync(p => p.ClientId == 5));
        PaymentTransaction payment = await db.PaymentTransactions.SingleAsync(p => p.ClientId == 5);
        Assert.Equal("actor-5", payment.ReceivedByUserId);
        mikroTik.VerifyAll();
    }

    [Fact]
    public async Task RenewFromWalletAsync_Expired_ExtendsFromExpirationDate()
    {
        await using ApplicationDbContext db = CreateDb();
        DateTime expired = new(2026, 8, 10);
        SeedClient(db, balance: 1000m, expiration: expired);
        db.Users.Add(new ApplicationUser { Id = "actor-5", UserName = "self", ClientId = 5, NetworkId = 2 });
        await db.SaveChangesAsync();

        ClientSelfRenewalService sut = CreateSut(db, OverdueRenewalPolicy.OneMonthOnly, out Mock<IMikroTikPppoeUserService> mikroTik);
        ClientOperationOutcome outcome = await sut.RenewFromWalletAsync(5, "actor-5");

        Assert.True(outcome.IsSuccess);
        Client updated = await db.Clients.FirstAsync(c => c.Id == 5);
        Assert.Equal(900m, updated.Balance);
        Assert.NotNull(updated.AccountExpirationDate);
        Assert.True(updated.AccountExpirationDate > DateTime.Now);
        mikroTik.Verify(
            m => m.RenewPPPoESubscription("self", 3, It.Is<DateTime>(d => d > DateTime.Now)),
            Times.Once);
    }

    [Fact]
    public async Task RenewFromWalletAsync_PayArrears_ChargesPendingMonthsFromExpiration()
    {
        await using ApplicationDbContext db = CreateDb();
        DateTime expired = DateTime.Now.Date.AddMonths(-2).AddDays(-3);
        SeedClient(db, balance: 1000m, expiration: expired);
        db.Users.Add(new ApplicationUser { Id = "actor-5", UserName = "self", ClientId = 5, NetworkId = 2 });
        await db.SaveChangesAsync();

        int pending = RadaTik.Domain.CollectionPoint.SubscriptionRenewalMath.ResolveBillableMonths(
            expired,
            DateTime.Now,
            OverdueRenewalPolicy.PayArrears);

        ClientSelfRenewalService sut = CreateSut(db, OverdueRenewalPolicy.PayArrears, out Mock<IMikroTikPppoeUserService> mikroTik);
        ClientOperationOutcome outcome = await sut.RenewFromWalletAsync(5, "actor-5");

        Assert.True(outcome.IsSuccess);
        Client updated = await db.Clients.FirstAsync(c => c.Id == 5);
        Assert.Equal(1000m - (100m * pending), updated.Balance);
        Assert.Equal(expired.AddMonths(pending), updated.AccountExpirationDate);
        mikroTik.VerifyAll();
    }

    [Fact]
    public async Task RenewFromWalletAsync_WithoutActor_FailsClosed()
    {
        await using ApplicationDbContext db = CreateDb();
        SeedClient(db, balance: 1000m, expiration: null);
        await db.SaveChangesAsync();

        ClientSelfRenewalService sut = CreateSut(db, OverdueRenewalPolicy.OneMonthOnly, out _);
        ClientOperationOutcome outcome = await sut.RenewFromWalletAsync(5);

        Assert.False(outcome.IsSuccess);
        Client updated = await db.Clients.FirstAsync(c => c.Id == 5);
        Assert.Equal(1000m, updated.Balance);
        Assert.Equal(0, await db.PaymentTransactions.CountAsync());
    }

    private static ClientSelfRenewalService CreateSut(
        ApplicationDbContext db,
        OverdueRenewalPolicy policy,
        out Mock<IMikroTikPppoeUserService> mikroTik)
    {
        Mock<IClientRenewalGuardService> guard = new();
        guard.Setup(g => g.CheckBlockingInvoicesAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RenewalBlockResult { CanRenew = true });

        mikroTik = new Mock<IMikroTikPppoeUserService>(MockBehavior.Strict);
        mikroTik
            .Setup(m => m.RenewPPPoESubscription("self", 3, It.IsAny<DateTime>()))
            .ReturnsAsync(true);

        Mock<ISmartPaySettingsService> settings = new();
        settings.Setup(s => s.GetOptionsForNetworkAsync(2, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SmartPayCompanyOptions
            {
                OverdueRenewalPolicy = policy
            });

        Mock<ICollectionCommissionChargeService> commission = new();
        commission
            .Setup(c => c.ChargeAfterPaymentRecordedAsync(It.IsAny<int>(), It.IsAny<decimal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CollectionCommissionChargeResult { Success = true });

        ClientPortalSelfRenewOrchestrator orchestrator = new(
            db,
            guard.Object,
            mikroTik.Object,
            commission.Object,
            new ClientVipPolicyService(db),
            settings.Object);

        return new ClientSelfRenewalService(db, orchestrator);
    }

    private static void SeedClient(ApplicationDbContext db, decimal balance, DateTime? expiration)
    {
        db.Profiles.Add(new Profile
        {
            Id = 1,
            Name = "10M",
            Price = 100m,
            VATPercentage = 0m,
            NetworkId = 2,
            MikroTikServerId = 3
        });
        db.Clients.Add(new Client
        {
            Id = 5,
            Name = "self",
            UserName = "self",
            Password = "p",
            SID = "1234567890",
            PhoneNumber = "0",
            ProfileId = 1,
            NetworkId = 2,
            Balance = balance,
            MikroTikServerId = 3,
            AccountExpirationDate = expiration
        });
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
