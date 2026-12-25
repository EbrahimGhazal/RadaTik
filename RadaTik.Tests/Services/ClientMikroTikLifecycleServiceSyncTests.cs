using Microsoft.EntityFrameworkCore;
using Moq;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services.Clients;
using RadaTik.Services.MikroTik;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class ClientMikroTikLifecycleServiceSyncTests
{
    [Fact]
    public async Task SyncWithMikroTikAsync_CallsUpdateWhichUpsertsFromDatabase()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Clients.Add(CreateClient(3, profileName: "10M"));
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        mikroTik
            .Setup(m => m.UpdatePPPoEUser(It.Is<Client>(c =>
                c.Id == 3 && c.Password == "pass" && c.ProfileName == "10M")))
            .ReturnsAsync(true);

        ClientMikroTikRenewalService renewal = new(db, mikroTik.Object);
        ClientMikroTikExpirationService expiration = new(db, mikroTik.Object);
        ClientMikroTikLifecycleService sut = new(db, mikroTik.Object, renewal, expiration);
        ClientOperationOutcome outcome = await sut.SyncWithMikroTikAsync(3, 2);

        Assert.True(outcome.IsSuccess);
        Assert.Contains("مزامنة", outcome.SuccessMessage ?? string.Empty);
        mikroTik.Verify(m => m.CheckUserExists(It.IsAny<string>(), It.IsAny<int>()), Times.Never);
        mikroTik.Verify(m => m.AddPPPoEUser(It.IsAny<Client>()), Times.Never);
        mikroTik.Verify(m => m.AddPPPoEUser(It.IsAny<Client>(), It.IsAny<CancellationToken>()), Times.Never);
        mikroTik.VerifyAll();
    }

    [Fact]
    public async Task SyncWithMikroTikAsync_PrefersProfileNameFromLinkedProfile()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Profiles.Add(new Profile { Id = 1, Name = "20M" });
        db.Clients.Add(CreateClient(3, profileName: "stale-name"));
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        mikroTik
            .Setup(m => m.UpdatePPPoEUser(It.Is<Client>(c => c.ProfileName == "20M")))
            .ReturnsAsync(true);

        ClientMikroTikRenewalService renewal = new(db, mikroTik.Object);
        ClientMikroTikExpirationService expiration = new(db, mikroTik.Object);
        ClientMikroTikLifecycleService sut = new(db, mikroTik.Object, renewal, expiration);
        ClientOperationOutcome outcome = await sut.SyncWithMikroTikAsync(3, 2);

        Assert.True(outcome.IsSuccess);
        mikroTik.VerifyAll();
    }

    [Fact]
    public async Task SyncWithMikroTikAsync_WhenNoMikroTikServer_Fails()
    {
        await using ApplicationDbContext db = CreateDb();
        Client client = CreateClient(3, profileName: "10M");
        client.MikroTikServerId = null;
        db.Clients.Add(client);
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        ClientMikroTikRenewalService renewal = new(db, mikroTik.Object);
        ClientMikroTikExpirationService expiration = new(db, mikroTik.Object);
        ClientMikroTikLifecycleService sut = new(db, mikroTik.Object, renewal, expiration);
        ClientOperationOutcome outcome = await sut.SyncWithMikroTikAsync(3, 2);

        Assert.False(outcome.IsSuccess);
        Assert.Contains("خادم", outcome.ErrorMessage ?? string.Empty);
        mikroTik.VerifyAll();
    }

    [Fact]
    public async Task SyncWithMikroTikAsync_WhenMikroTikUnreachable_ReturnsFriendlyFailure()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Clients.Add(CreateClient(3, profileName: "10M"));
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        mikroTik
            .Setup(m => m.UpdatePPPoEUser(It.IsAny<Client>()))
            .ThrowsAsync(new InvalidOperationException("فشل الاتصال بالخادم 1.2.3.4:8728 بعد 2 محاولات"));

        ClientMikroTikRenewalService renewal = new(db, mikroTik.Object);
        ClientMikroTikExpirationService expiration = new(db, mikroTik.Object);
        ClientMikroTikLifecycleService sut = new(db, mikroTik.Object, renewal, expiration);
        ClientOperationOutcome outcome = await sut.SyncWithMikroTikAsync(3, 2);

        Assert.False(outcome.IsSuccess);
        Assert.False(string.IsNullOrWhiteSpace(outcome.ErrorMessage));
        mikroTik.VerifyAll();
    }

    [Fact]
    public async Task QuickExtendAsync_AddsDaysAndCallsMikroTik()
    {
        await using ApplicationDbContext db = CreateDb();
        DateTime current = DateTime.Now.AddDays(5);
        db.Clients.Add(new Client
        {
            Id = 4,
            Name = "extend",
            UserName = "extend",
            Password = "pass",
            SID = "1234567890",
            PhoneNumber = "0999999999",
            ProfileId = 1,
            NetworkId = 2,
            MikroTikServerId = 9,
            AccountExpirationDate = current
        });
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        mikroTik
            .Setup(m => m.RenewPPPoESubscription("extend", 9, It.IsAny<DateTime>()))
            .ReturnsAsync(true);

        ClientMikroTikRenewalService renewal = new(db, mikroTik.Object);
        ClientMikroTikExpirationService expiration = new(db, mikroTik.Object);
        ClientMikroTikLifecycleService sut = new(db, mikroTik.Object, renewal, expiration);
        ClientOperationOutcome outcome = await sut.QuickExtendAsync(4, 2, 7);

        Assert.True(outcome.IsSuccess);
        Client updated = await db.Clients.SingleAsync(c => c.Id == 4);
        Assert.Equal(current.AddDays(7).Date, updated.AccountExpirationDate!.Value.Date);
    }

    [Fact]
    public async Task RenewSubscriptionAsync_WhenDisconnected_ReactivatesClientAndCallsMikroTik()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Clients.Add(new Client
        {
            Id = 11,
            Name = "test",
            UserName = "test",
            Password = "weak",
            SID = "1234567890",
            PhoneNumber = "0999999999",
            ProfileId = 1,
            NetworkId = 2,
            MikroTikServerId = 9,
            IsActive = false,
            ConnectionStatus = "منتهي الصلاحية",
            AccountExpirationDate = DateTime.Now.AddDays(-3)
        });
        await db.SaveChangesAsync();

        DateTime newExpiration = DateTime.Now.AddMonths(1);
        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        mikroTik
            .Setup(m => m.RenewPPPoESubscription("test", 9, It.Is<DateTime>(d => d.Date == newExpiration.Date)))
            .ReturnsAsync(true);

        ClientMikroTikRenewalService renewal = new(db, mikroTik.Object);
        ClientMikroTikExpirationService expiration = new(db, mikroTik.Object);
        ClientMikroTikLifecycleService sut = new(db, mikroTik.Object, renewal, expiration);
        ClientOperationOutcome outcome = await sut.RenewSubscriptionAsync(11, 2, newExpiration, renewDays: null);

        Assert.True(outcome.IsSuccess);
        Client updated = await db.Clients.SingleAsync(c => c.Id == 11);
        Assert.True(updated.IsActive);
        Assert.Equal("مفعل", updated.ConnectionStatus);
        Assert.Equal(newExpiration.Date, updated.AccountExpirationDate!.Value.Date);
        mikroTik.VerifyAll();
    }

    [Fact]
    public async Task RenewOneMonthAsync_WhenDisconnected_ReactivatesClient()
    {
        await using ApplicationDbContext db = CreateDb();
        DateTime expired = DateTime.Now.Date.AddDays(-3);
        db.Clients.Add(new Client
        {
            Id = 12,
            Name = "test-month",
            UserName = "test-month",
            Password = "weak",
            SID = "1234567890",
            PhoneNumber = "0999999999",
            ProfileId = 1,
            NetworkId = 2,
            MikroTikServerId = 9,
            IsActive = false,
            AccountExpirationDate = expired
        });
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        mikroTik
            .Setup(m => m.RenewPPPoESubscription("test-month", 9, It.IsAny<DateTime>()))
            .ReturnsAsync(true);

        ClientMikroTikRenewalService renewal = new(db, mikroTik.Object);
        ClientMikroTikExpirationService expiration = new(db, mikroTik.Object);
        ClientMikroTikLifecycleService sut = new(db, mikroTik.Object, renewal, expiration);
        ClientOperationOutcome outcome = await sut.RenewOneMonthAsync(12, 2);

        Assert.True(outcome.IsSuccess);
        Client updated = await db.Clients.SingleAsync(c => c.Id == 12);
        Assert.True(updated.IsActive);
        Assert.Equal("مفعل", updated.ConnectionStatus);
        mikroTik.VerifyAll();
    }

    private static Client CreateClient(int id, string profileName) => new()
    {
        Id = id,
        Name = "sync",
        UserName = "sync-me",
        Password = "pass",
        SID = "1234567890",
        PhoneNumber = "0999999999",
        ProfileId = 1,
        ProfileName = profileName,
        NetworkId = 2,
        MikroTikServerId = 9
    };

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options);
    }
}
