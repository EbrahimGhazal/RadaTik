using Microsoft.EntityFrameworkCore;
using Moq;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services.Clients;
using RadaTik.Services.MikroTik;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class ClientMikroTikLifecycleServiceBulkChangeProfileTests
{
    [Fact]
    public async Task BulkChangeProfileAsync_NoSelection_ReturnsFail()
    {
        await using ApplicationDbContext db = CreateDb();
        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        ClientMikroTikRenewalService renewal = new(db, mikroTik.Object);
        ClientMikroTikExpirationService expiration = new(db, mikroTik.Object);
        ClientMikroTikLifecycleService sut = new(db, mikroTik.Object, renewal, expiration);

        BulkChangeProfileResult result = await sut.BulkChangeProfileAsync(10, Array.Empty<int>(), 1);

        Assert.False(result.Success);
        Assert.Contains("تحديد", result.Message);
        mikroTik.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task BulkChangeProfileAsync_MixedServers_ReturnsFail()
    {
        await using ApplicationDbContext db = CreateDb();
        db.MikroTikServers.Add(Server(2, 10));
        db.MikroTikServers.Add(Server(3, 10));
        db.Profiles.Add(Profile(20, 2, "20M"));
        db.Clients.Add(MinimalClient(1, "a", 10, 2, 20));
        db.Clients.Add(MinimalClient(2, "b", 10, 3, 20));
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        ClientMikroTikRenewalService renewal = new(db, mikroTik.Object);
        ClientMikroTikExpirationService expiration = new(db, mikroTik.Object);
        ClientMikroTikLifecycleService sut = new(db, mikroTik.Object, renewal, expiration);

        BulkChangeProfileResult result = await sut.BulkChangeProfileAsync(10, [1, 2], 20);

        Assert.False(result.Success);
        Assert.Contains("نفس السيرفر", result.Message);
        mikroTik.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task BulkChangeProfileAsync_SameServer_UpdatesDbAndSyncsMikroTik()
    {
        await using ApplicationDbContext db = CreateDb();
        db.MikroTikServers.Add(Server(5, 10));
        db.Profiles.Add(Profile(11, 5, "10M"));
        db.Profiles.Add(Profile(12, 5, "50M"));
        db.Clients.Add(MinimalClient(1, "user-a", 10, 5, 11));
        db.Clients.Add(MinimalClient(2, "user-b", 10, 5, 11));
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        mikroTik
            .Setup(m => m.DisconnectActiveUser(5, It.IsAny<string>()))
            .ReturnsAsync(true);

        ClientMikroTikRenewalService renewal = new(db, mikroTik.Object);
        ClientMikroTikExpirationService expiration = new(db, mikroTik.Object);
        ClientMikroTikLifecycleService sut = new(db, mikroTik.Object, renewal, expiration);
        BulkChangeProfileResult result = await sut.BulkChangeProfileAsync(10, [1, 2], 12);

        Assert.True(result.Success);
        Assert.Equal(2, result.UpdatedCount);
        Assert.Equal(2, result.SyncedCount);
        Assert.Equal(0, result.SyncFailedCount);
        Assert.Equal("50M", result.ProfileName);
        Assert.Equal(12, (await db.Clients.SingleAsync(c => c.Id == 1)).ProfileId);
        Assert.Equal("50M", (await db.Clients.SingleAsync(c => c.Id == 1)).ProfileName);
        Assert.Equal(12, (await db.Clients.SingleAsync(c => c.Id == 2)).ProfileId);
        // المزامنة تتم عبر طابور SaveChanges؛ هنا نقطع الجلسات فقط لتطبيق السرعة فوراً
        mikroTik.Verify(m => m.UpdatePPPoEUser(It.IsAny<Client>()), Times.Never);
        mikroTik.Verify(m => m.DisconnectActiveUser(5, It.IsAny<string>()), Times.Exactly(2));
        mikroTik.VerifyAll();
    }

    [Fact]
    public async Task BulkChangeProfileAsync_ProfileOnOtherServer_ReturnsFail()
    {
        await using ApplicationDbContext db = CreateDb();
        db.MikroTikServers.Add(Server(5, 10));
        db.MikroTikServers.Add(Server(6, 10));
        db.Profiles.Add(Profile(11, 5, "10M"));
        db.Profiles.Add(Profile(99, 6, "Other"));
        db.Clients.Add(MinimalClient(1, "user-a", 10, 5, 11));
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        ClientMikroTikRenewalService renewal = new(db, mikroTik.Object);
        ClientMikroTikExpirationService expiration = new(db, mikroTik.Object);
        ClientMikroTikLifecycleService sut = new(db, mikroTik.Object, renewal, expiration);

        BulkChangeProfileResult result = await sut.BulkChangeProfileAsync(10, [1], 99);

        Assert.False(result.Success);
        Assert.Contains("البروفايل", result.Message);
        mikroTik.VerifyNoOtherCalls();
    }

    private static Client MinimalClient(int id, string userName, int networkId, int serverId, int profileId) =>
        new()
        {
            Id = id,
            Name = userName,
            UserName = userName,
            Password = "pass",
            SID = "1234567890",
            PhoneNumber = "0999999999",
            NetworkId = networkId,
            ProfileId = profileId,
            ProfileName = "old",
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

    private static Profile Profile(int id, int serverId, string name) =>
        new()
        {
            Id = id,
            Name = name,
            MikroTikServerId = serverId,
            IsActive = true,
            DownloadSpeed = 10,
            Price = 1000
        };

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
