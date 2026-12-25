using Microsoft.EntityFrameworkCore;
using Moq;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services.Clients;
using RadaTik.Services.MikroTik;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class ClientMikroTikLifecycleServiceBulkRenewTests
{
    [Fact]
    public async Task BulkRenewOneMonthAsync_NoSelection_ReturnsFail()
    {
        await using ApplicationDbContext db = CreateDb();
        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        ClientMikroTikRenewalService renewal = new(db, mikroTik.Object);
        ClientMikroTikExpirationService expiration = new(db, mikroTik.Object);
        ClientMikroTikLifecycleService sut = new(db, mikroTik.Object, renewal, expiration);

        BulkRenewClientsResult result = await sut.BulkRenewOneMonthAsync(10, Array.Empty<int>());

        Assert.False(result.Success);
        Assert.Contains("تحديد", result.Message);
        mikroTik.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task BulkRenewOneMonthAsync_RenewsSelectedClients()
    {
        await using ApplicationDbContext db = CreateDb();
        db.MikroTikServers.Add(Server(5, 10));
        Client a = MinimalClient(1, "user-a", 10, 5);
        a.AccountExpirationDate = new DateTime(2026, 10, 1);
        Client b = MinimalClient(2, "user-b", 10, 5);
        b.AccountExpirationDate = new DateTime(2026, 9, 15);
        db.Clients.Add(a);
        db.Clients.Add(b);
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        mikroTik
            .Setup(m => m.RenewPPPoESubscription("user-a", 5, It.IsAny<DateTime>()))
            .ReturnsAsync(true);
        mikroTik
            .Setup(m => m.RenewPPPoESubscription("user-b", 5, It.IsAny<DateTime>()))
            .ReturnsAsync(true);

        ClientMikroTikRenewalService renewal = new(db, mikroTik.Object);
        ClientMikroTikExpirationService expiration = new(db, mikroTik.Object);
        ClientMikroTikLifecycleService sut = new(db, mikroTik.Object, renewal, expiration);
        BulkRenewClientsResult result = await sut.BulkRenewOneMonthAsync(10, [1, 2]);

        Assert.True(result.Success);
        Assert.Equal(2, result.SucceededCount);
        Assert.Equal(0, result.FailedCount);

        Client? renewedA = await db.Clients.FindAsync(1);
        Client? renewedB = await db.Clients.FindAsync(2);
        Assert.NotNull(renewedA);
        Assert.NotNull(renewedB);
        Assert.Equal(new DateTime(2026, 10, 31), renewedA.AccountExpirationDate);
        Assert.Equal(new DateTime(2026, 10, 14), renewedB.AccountExpirationDate);
        Assert.True(renewedA.IsActive);
        Assert.True(renewedB.IsActive);

        mikroTik.Verify(m => m.RenewPPPoESubscription("user-a", 5, It.IsAny<DateTime>()), Times.Once);
        mikroTik.Verify(m => m.RenewPPPoESubscription("user-b", 5, It.IsAny<DateTime>()), Times.Once);
        mikroTik.VerifyAll();
    }

    [Fact]
    public async Task BulkRenewOneMonthAsync_CapsTo25PerRequest()
    {
        await using ApplicationDbContext db = CreateDb();
        db.MikroTikServers.Add(Server(5, 10));
        for (int i = 1; i <= 30; i++)
        {
            Client c = MinimalClient(i, "user-" + i, 10, 5);
            c.AccountExpirationDate = new DateTime(2026, 10, 1);
            db.Clients.Add(c);
        }
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Loose);
        mikroTik
            .Setup(m => m.RenewPPPoESubscription(It.IsAny<string>(), 5, It.IsAny<DateTime>()))
            .ReturnsAsync(true);

        ClientMikroTikRenewalService renewal = new(db, mikroTik.Object);
        ClientMikroTikExpirationService expiration = new(db, mikroTik.Object);
        ClientMikroTikLifecycleService sut = new(db, mikroTik.Object, renewal, expiration);
        int[] ids = Enumerable.Range(1, 30).ToArray();
        BulkRenewClientsResult result = await sut.BulkRenewOneMonthAsync(10, ids);

        Assert.True(result.Success);
        Assert.Equal(25, result.RequestedCount);
        Assert.Equal(25, result.SucceededCount);
        mikroTik.Verify(
            m => m.RenewPPPoESubscription(It.IsAny<string>(), 5, It.IsAny<DateTime>()),
            Times.Exactly(25));
    }

    private static Client MinimalClient(int id, string userName, int networkId, int serverId) =>
        new()
        {
            Id = id,
            Name = userName,
            UserName = userName,
            Password = "pass",
            SID = "1234567890",
            PhoneNumber = "0999999999",
            NetworkId = networkId,
            ProfileId = 1,
            IsActive = false,
            ConnectionStatus = "موقوف",
            MikroTikServerId = serverId
        };

    private static MikroTikServer Server(int id, int networkId) =>
        new()
        {
            Id = id,
            Name = "tower-" + id,
            Host = "10.0.0." + id,
            Port = 8728,
            User = "admin",
            Pass = "secret",
            NetworkId = networkId,
            IsActive = true
        };

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
