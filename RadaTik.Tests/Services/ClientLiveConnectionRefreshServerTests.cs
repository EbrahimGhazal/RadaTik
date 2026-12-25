using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services.Clients;
using RadaTik.Services.MikroTik;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class ClientLiveConnectionRefreshServerTests
{
    [Fact]
    public async Task RefreshServerAsync_EmptySuccess_ClearsStaleSessions()
    {
        await using ApplicationDbContext db = CreateDb();
        SeedTower(db);
        await db.SaveChangesAsync();

        ClientLiveConnectionStore store = new();
        store.SetServerResult(10, ["user-a"], succeeded: true);
        Mock<IMikroTikPppoeUserService> mikrotik = new();
        mikrotik
            .Setup(m => m.QueryActivePppSessionNamesByServerAsync(
                It.IsAny<IReadOnlyCollection<int>>(),
                It.IsAny<CancellationToken>(),
                It.IsAny<Func<PppActiveSessionQueryResult, CancellationToken, Task>?>()))
            .ReturnsAsync([new PppActiveSessionQueryResult(10, [], Succeeded: true)]);

        ClientLiveConnectionRefreshService sut = CreateSut(db, mikrotik.Object, store);

        ServerLiveRefreshResult result = await sut.RefreshServerAsync(2, 10);

        Assert.Equal(ServerLiveRefreshStatus.Updated, result.Status);
        Assert.True(store.TryGetServerSnapshot(10, out ServerPppSessionsSnapshot? snapshot));
        Assert.NotNull(snapshot);
        Assert.True(snapshot!.Succeeded);
        Assert.Empty(snapshot.Names);
        Assert.True(store.TryGetCompanySnapshot(1, out CompanyLiveConnectionSnapshot? company));
        Assert.NotNull(company);
        Assert.True(company!.Ready);
        Assert.Empty(company.ConnectedClientIds);
    }

    [Fact]
    public async Task RefreshServerAsync_LiveSession_MarksThatSubscriberConnected()
    {
        await using ApplicationDbContext db = CreateDb();
        SeedTower(db);
        await db.SaveChangesAsync();

        ClientLiveConnectionStore store = new();
        Mock<IMikroTikPppoeUserService> mikrotik = new();
        mikrotik
            .Setup(m => m.QueryActivePppSessionNamesByServerAsync(
                It.IsAny<IReadOnlyCollection<int>>(),
                It.IsAny<CancellationToken>(),
                It.IsAny<Func<PppActiveSessionQueryResult, CancellationToken, Task>?>()))
            .ReturnsAsync([new PppActiveSessionQueryResult(10, ["user-a"], Succeeded: true)]);

        ClientLiveConnectionRefreshService sut = CreateSut(db, mikrotik.Object, store);

        ServerLiveRefreshResult result = await sut.RefreshServerAsync(2, 10);

        Assert.Equal(ServerLiveRefreshStatus.Updated, result.Status);
        Assert.True(store.TryGetCompanySnapshot(1, out CompanyLiveConnectionSnapshot? company));
        Assert.NotNull(company);
        Assert.Contains(1, company!.ConnectedClientIds);
    }

    [Fact]
    public async Task RefreshServerAsync_UnknownServer_DoesNotQueryRouter()
    {
        await using ApplicationDbContext db = CreateDb();
        SeedTower(db);
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikrotik = new();
        ClientLiveConnectionRefreshService sut = CreateSut(db, mikrotik.Object, new ClientLiveConnectionStore());

        ServerLiveRefreshResult result = await sut.RefreshServerAsync(2, 99);

        Assert.Equal(ServerLiveRefreshStatus.NotFound, result.Status);
        mikrotik.Verify(
            m => m.QueryActivePppSessionNamesByServerAsync(
                It.IsAny<IReadOnlyCollection<int>>(),
                It.IsAny<CancellationToken>(),
                It.IsAny<Func<PppActiveSessionQueryResult, CancellationToken, Task>?>()),
            Times.Never);
    }

    [Fact]
    public async Task RefreshServerAsync_TransientFailure_KeepsLastGoodSessions()
    {
        await using ApplicationDbContext db = CreateDb();
        SeedTower(db);
        await db.SaveChangesAsync();

        ClientLiveConnectionStore store = new();
        store.SetServerResult(10, ["user-a"], succeeded: true);
        Mock<IMikroTikPppoeUserService> mikrotik = new();
        mikrotik
            .Setup(m => m.QueryActivePppSessionNamesByServerAsync(
                It.IsAny<IReadOnlyCollection<int>>(),
                It.IsAny<CancellationToken>(),
                It.IsAny<Func<PppActiveSessionQueryResult, CancellationToken, Task>?>()))
            .ReturnsAsync([new PppActiveSessionQueryResult(10, [], Succeeded: false)]);

        ClientLiveConnectionRefreshService sut = CreateSut(db, mikrotik.Object, store);

        ServerLiveRefreshResult result = await sut.RefreshServerAsync(2, 10);

        Assert.Equal(ServerLiveRefreshStatus.Updated, result.Status);
        Assert.True(store.TryGetServerSnapshot(10, out ServerPppSessionsSnapshot? snapshot));
        Assert.True(snapshot!.Succeeded);
        Assert.Contains("user-a", snapshot.Names);
        Assert.True(store.TryGetCompanySnapshot(1, out CompanyLiveConnectionSnapshot? company));
        Assert.Contains(1, company!.ConnectedClientIds);
    }

    private static void SeedTower(ApplicationDbContext db)
    {
        db.Networks.Add(new Network { Id = 2, Name = "Branch", ParentNetworkId = 1 });
        db.MikroTikServers.Add(new MikroTikServer
        {
            Id = 10,
            Name = "Tower-A",
            Host = "1.1.1.1",
            User = "admin",
            Pass = "x",
            NetworkId = 2,
            IsActive = true
        });
        db.Clients.Add(new Client
        {
            Id = 1,
            Name = "A",
            UserName = "user-a",
            Password = "p",
            SID = "1",
            PhoneNumber = "0",
            NetworkId = 2,
            MikroTikServerId = 10,
            IsActive = true
        });
    }

    private static ClientLiveConnectionRefreshService CreateSut(
        ApplicationDbContext db,
        IMikroTikPppoeUserService mikrotik,
        ClientLiveConnectionStore store) =>
        new(
            db,
            mikrotik,
            store,
            Mock.Of<IServiceScopeFactory>(),
            new RadaTik.Services.SubscriberActivityService(db),
            NullLogger<ClientLiveConnectionRefreshService>.Instance);

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
