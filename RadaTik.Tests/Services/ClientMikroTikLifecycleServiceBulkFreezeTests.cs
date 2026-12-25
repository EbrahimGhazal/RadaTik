using Microsoft.EntityFrameworkCore;
using Moq;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services.Clients;
using RadaTik.Services.MikroTik;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class ClientMikroTikLifecycleServiceBulkFreezeTests
{
    [Fact]
    public async Task BulkFreezeOrUnfreezeAsync_NoSelection_ReturnsFail()
    {
        await using ApplicationDbContext db = CreateDb();
        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        ClientMikroTikRenewalService renewal = new(db, mikroTik.Object);
        ClientMikroTikExpirationService expiration = new(db, mikroTik.Object);
        ClientMikroTikLifecycleService sut = new(db, mikroTik.Object, renewal, expiration);

        BulkFreezeClientsResult result = await sut.BulkFreezeOrUnfreezeAsync(10, Array.Empty<int>(), freeze: true);

        Assert.False(result.Success);
        Assert.Contains("تحديد", result.Message);
        mikroTik.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task BulkFreezeOrUnfreezeAsync_FreezesSelectedClients()
    {
        await using ApplicationDbContext db = CreateDb();
        db.MikroTikServers.Add(Server(5, 10));
        db.Clients.Add(MinimalClient(1, "user-a", 10, 5));
        db.Clients.Add(MinimalClient(2, "user-b", 10, 5));
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        mikroTik.Setup(m => m.FreezeAccount(5, "user-a")).ReturnsAsync(true);
        mikroTik.Setup(m => m.FreezeAccount(5, "user-b")).ReturnsAsync(true);

        ClientMikroTikRenewalService renewal = new(db, mikroTik.Object);
        ClientMikroTikExpirationService expiration = new(db, mikroTik.Object);
        ClientMikroTikLifecycleService sut = new(db, mikroTik.Object, renewal, expiration);
        BulkFreezeClientsResult result = await sut.BulkFreezeOrUnfreezeAsync(10, [1, 2], freeze: true);

        Assert.True(result.Success);
        Assert.Equal(2, result.SucceededCount);
        Assert.Equal(0, result.FailedCount);
        mikroTik.Verify(m => m.FreezeAccount(5, "user-a"), Times.Once);
        mikroTik.Verify(m => m.FreezeAccount(5, "user-b"), Times.Once);
        mikroTik.VerifyAll();
    }

    [Fact]
    public async Task BulkFreezeOrUnfreezeAsync_UnfreezesSelectedClients()
    {
        await using ApplicationDbContext db = CreateDb();
        db.MikroTikServers.Add(Server(5, 10));
        db.Clients.Add(MinimalClient(1, "user-a", 10, 5));
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        mikroTik.Setup(m => m.UnfreezeAccount(5, "user-a")).ReturnsAsync(true);

        ClientMikroTikRenewalService renewal = new(db, mikroTik.Object);
        ClientMikroTikExpirationService expiration = new(db, mikroTik.Object);
        ClientMikroTikLifecycleService sut = new(db, mikroTik.Object, renewal, expiration);
        BulkFreezeClientsResult result = await sut.BulkFreezeOrUnfreezeAsync(10, [1], freeze: false);

        Assert.True(result.Success);
        Assert.Equal(1, result.SucceededCount);
        mikroTik.Verify(m => m.UnfreezeAccount(5, "user-a"), Times.Once);
        mikroTik.VerifyAll();
    }

    [Fact]
    public async Task BulkFreezeOrUnfreezeAsync_WithTargetServers_AppliesIntersectionOnly()
    {
        await using ApplicationDbContext db = CreateDb();
        db.MikroTikServers.Add(Server(5, 10));
        db.MikroTikServers.Add(Server(6, 10));
        db.Clients.Add(MinimalClient(1, "user-a", 10, 5));
        db.ClientServerPresences.Add(new ClientServerPresence
        {
            ClientId = 1,
            MikroTikServerId = 5,
            Role = ClientServerPresenceRole.Primary
        });
        db.ClientServerPresences.Add(new ClientServerPresence
        {
            ClientId = 1,
            MikroTikServerId = 6,
            Role = ClientServerPresenceRole.Standby
        });
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        mikroTik.Setup(m => m.FreezeAccount(6, "user-a")).ReturnsAsync(true);

        ClientMikroTikRenewalService renewal = new(db, mikroTik.Object);
        ClientMikroTikExpirationService expiration = new(db, mikroTik.Object);
        ClientMikroTikLifecycleService sut = new(db, mikroTik.Object, renewal, expiration);
        BulkFreezeClientsResult result = await sut.BulkFreezeOrUnfreezeAsync(10, [1], freeze: true, targetServerIds: [6]);

        Assert.True(result.Success);
        Assert.Equal(1, result.SucceededCount);
        mikroTik.Verify(m => m.FreezeAccount(6, "user-a"), Times.Once);
        mikroTik.Verify(m => m.FreezeAccount(5, It.IsAny<string>()), Times.Never);
        mikroTik.VerifyAll();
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
            IsActive = true,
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
