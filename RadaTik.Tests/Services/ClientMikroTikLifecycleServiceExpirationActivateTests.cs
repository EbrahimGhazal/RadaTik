using Microsoft.EntityFrameworkCore;
using Moq;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services.Clients;
using RadaTik.Services.MikroTik;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class ClientMikroTikLifecycleServiceExpirationActivateTests
{
    [Fact]
    public async Task SetAccountExpirationDateAsync_FutureDate_ReactivatesClient()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Clients.Add(MinimalClient(1, isActive: false, expiration: DateTime.Now.AddDays(-2), status: "منتهي الصلاحية"));
        await db.SaveChangesAsync();

        ClientMikroTikRenewalService renewal = new(db, new Mock<IMikroTikPppoeUserService>(MockBehavior.Strict).Object);
        ClientMikroTikExpirationService expiration = new(db, new Mock<IMikroTikPppoeUserService>(MockBehavior.Strict).Object);
        ClientMikroTikLifecycleService sut = new(db, new Mock<IMikroTikPppoeUserService>(MockBehavior.Strict).Object, renewal, expiration);
        DateTime future = DateTime.Now.Date.AddDays(2);

        ClientOperationOutcome outcome = await sut.SetAccountExpirationDateAsync(1, 10, future);

        Assert.True(outcome.IsSuccess);
        Client updated = await db.Clients.SingleAsync(c => c.Id == 1);
        Assert.True(updated.IsActive);
        Assert.Equal("مفعل", updated.ConnectionStatus);
        Assert.Equal(future, updated.AccountExpirationDate);
    }

    [Fact]
    public async Task UnfreezeAsync_WithValidExpiration_SetsIsActiveTrue()
    {
        await using ApplicationDbContext db = CreateDb();
        db.MikroTikServers.Add(new MikroTikServer
        {
            Id = 5,
            Name = "tower",
            Host = "10.0.0.5",
            Port = 8728,
            User = "admin",
            Pass = "secret",
            NetworkId = 10,
            IsActive = true
        });
        db.Clients.Add(MinimalClient(1, isActive: false, expiration: DateTime.Now.Date.AddDays(2), status: "منتهي الصلاحية", serverId: 5));
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        mikroTik.Setup(m => m.UnfreezeAccount(5, "user-1")).ReturnsAsync(true);

        ClientMikroTikRenewalService renewal = new(db, mikroTik.Object);
        ClientMikroTikExpirationService expiration = new(db, mikroTik.Object);
        ClientMikroTikLifecycleService sut = new(db, mikroTik.Object, renewal, expiration);
        ClientOperationOutcome outcome = await sut.UnfreezeAsync(1, 10);

        Assert.True(outcome.IsSuccess);
        Client updated = await db.Clients.SingleAsync(c => c.Id == 1);
        Assert.True(updated.IsActive);
        Assert.Equal("مفعل", updated.ConnectionStatus);
        mikroTik.VerifyAll();
    }

    [Fact]
    public async Task HealInactiveClientsWithValidExpirationAsync_OnlyHealsExpiredStatusWithFutureDate()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Clients.Add(MinimalClient(1, isActive: false, expiration: DateTime.Now.AddDays(2), status: "منتهي الصلاحية"));
        db.Clients.Add(MinimalClient(2, isActive: false, expiration: DateTime.Now.AddDays(2), status: "معطل"));
        db.Clients.Add(MinimalClient(3, isActive: false, expiration: DateTime.Now.AddDays(-1), status: "منتهي الصلاحية"));
        await db.SaveChangesAsync();

        ClientMikroTikRenewalService renewal = new(db, new Mock<IMikroTikPppoeUserService>(MockBehavior.Strict).Object);
        ClientMikroTikExpirationService expiration = new(db, new Mock<IMikroTikPppoeUserService>(MockBehavior.Strict).Object);
        ClientMikroTikLifecycleService sut = new(db, new Mock<IMikroTikPppoeUserService>(MockBehavior.Strict).Object, renewal, expiration);
        int healed = await sut.HealInactiveClientsWithValidExpirationAsync();

        Assert.Equal(1, healed);
        Assert.True((await db.Clients.SingleAsync(c => c.Id == 1)).IsActive);
        Assert.False((await db.Clients.SingleAsync(c => c.Id == 2)).IsActive);
        Assert.False((await db.Clients.SingleAsync(c => c.Id == 3)).IsActive);
    }

    private static Client MinimalClient(
        int id,
        bool isActive,
        DateTime expiration,
        string status,
        int serverId = 5) =>
        new()
        {
            Id = id,
            Name = "user-" + id,
            UserName = "user-" + id,
            Password = "pass",
            SID = "1234567890",
            PhoneNumber = "0999999999",
            NetworkId = 10,
            ProfileId = 1,
            IsActive = isActive,
            ConnectionStatus = status,
            AccountExpirationDate = expiration,
            MikroTikServerId = serverId
        };

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
