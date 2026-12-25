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

public sealed class ClientLiveConnectionRefreshServiceTests
{
    [Fact]
    public async Task RefreshAll_SkipsInactiveServersAndMatchesConnectedClients()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 10, Name = "Company" });
        db.MikroTikServers.AddRange(
            Server(1, 10, active: true),
            Server(2, 10, active: false));
        db.Clients.AddRange(
            Client(11, 10, 1, "online-user"),
            Client(12, 10, 1, "offline-user"));
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        mikroTik
            .Setup(s => s.QueryActivePppSessionNamesByServerAsync(
                It.Is<IReadOnlyCollection<int>>(ids => ids.Contains(1) && !ids.Contains(2)),
                It.IsAny<CancellationToken>(),
                It.IsAny<Func<PppActiveSessionQueryResult, CancellationToken, Task>?>()))
            .ReturnsAsync(
            [
                new PppActiveSessionQueryResult(1, ["online-user"], Succeeded: true)
            ]);

        ClientLiveConnectionStore store = new();
        ClientLiveConnectionRefreshService sut = new(
            db,
            mikroTik.Object,
            store,
            Mock.Of<IServiceScopeFactory>(),
            new RadaTik.Services.SubscriberActivityService(db),
            NullLogger<ClientLiveConnectionRefreshService>.Instance);

        await sut.RefreshAllActiveServersAsync();

        Assert.True(store.TryGetCompanySnapshot(10, out CompanyLiveConnectionSnapshot? snapshot));
        Assert.True(snapshot!.Ready);
        Assert.Single(snapshot.ConnectedClientIds);
        Assert.Contains(11, snapshot.ConnectedClientIds);
        Assert.True(snapshot.ConnectedClientServers != null);
        Assert.True(snapshot.ConnectedClientServers!.TryGetValue(11, out IReadOnlyList<int>? servers));
        Assert.Equal(new[] { 1 }, servers!.ToArray());

        Client online = await db.Clients.SingleAsync(c => c.Id == 11);
        Client offline = await db.Clients.SingleAsync(c => c.Id == 12);
        Assert.NotNull(online.LastSeenOnlineUtc);
        Assert.Null(offline.LastSeenOnlineUtc);
        mikroTik.VerifyAll();
    }

    [Fact]
    public async Task RefreshAll_DoesNotClearLastSeenWhenRoutersFail()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 10, Name = "Company" });
        db.MikroTikServers.Add(Server(1, 10, active: true));
        DateTime previous = DateTime.UtcNow.AddDays(-2);
        Client client = Client(11, 10, 1, "online-user");
        client.LastSeenOnlineUtc = previous;
        db.Clients.Add(client);
        await db.SaveChangesAsync();

        ClientLiveConnectionStore store = new();
        store.SetCompanySnapshot(new CompanyLiveConnectionSnapshot(
            10,
            [11],
            DateTimeOffset.UtcNow.AddMinutes(-1),
            Ready: true));

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        mikroTik
            .Setup(s => s.QueryActivePppSessionNamesByServerAsync(
                It.IsAny<IReadOnlyCollection<int>>(),
                It.IsAny<CancellationToken>(),
                It.IsAny<Func<PppActiveSessionQueryResult, CancellationToken, Task>?>()))
            .ReturnsAsync(
            [
                new PppActiveSessionQueryResult(1, [], Succeeded: false)
            ]);

        ClientLiveConnectionRefreshService sut = new(
            db,
            mikroTik.Object,
            store,
            Mock.Of<IServiceScopeFactory>(),
            new RadaTik.Services.SubscriberActivityService(db),
            NullLogger<ClientLiveConnectionRefreshService>.Instance);

        await sut.RefreshAllActiveServersAsync();

        Client reloaded = await db.Clients.SingleAsync(c => c.Id == 11);
        Assert.Equal(previous, reloaded.LastSeenOnlineUtc);
    }

    [Fact]
    public async Task RefreshAll_ClearsConnectedClientsWhenRouterGoesOffline()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 10, Name = "Company" });
        db.MikroTikServers.Add(Server(1, 10, active: true));
        db.Clients.Add(Client(11, 10, 1, "online-user"));
        await db.SaveChangesAsync();

        ClientLiveConnectionStore store = new();
        store.SetServerResult(1, ["online-user"], succeeded: true);
        store.SetCompanySnapshot(new CompanyLiveConnectionSnapshot(
            10,
            [11],
            DateTimeOffset.UtcNow.AddMinutes(-1),
            Ready: true));

        store.SetServerResult(1, ["online-user"], succeeded: true);

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        mikroTik
            .Setup(s => s.QueryActivePppSessionNamesByServerAsync(
                It.IsAny<IReadOnlyCollection<int>>(),
                It.IsAny<CancellationToken>(),
                It.IsAny<Func<PppActiveSessionQueryResult, CancellationToken, Task>?>()))
            .ReturnsAsync(
            [
                new PppActiveSessionQueryResult(1, [], Succeeded: false)
            ]);

        ClientLiveConnectionRefreshService sut = new(
            db,
            mikroTik.Object,
            store,
            Mock.Of<IServiceScopeFactory>(),
            new RadaTik.Services.SubscriberActivityService(db),
            NullLogger<ClientLiveConnectionRefreshService>.Instance);

        // فشلان عابران: تبقى آخر قراءة ناجحة
        await sut.RefreshAllActiveServersAsync();
        await sut.RefreshAllActiveServersAsync();
        Assert.True(store.TryGetServerSnapshot(1, out ServerPppSessionsSnapshot? softSnap));
        Assert.True(softSnap!.Succeeded);
        Assert.Contains("online-user", softSnap.Names);

        // الفشل الثالث يؤكد الخروج من الخدمة ويمسح الجلسات
        await sut.RefreshAllActiveServersAsync();

        Assert.True(store.TryGetCompanySnapshot(10, out CompanyLiveConnectionSnapshot? snapshot));
        Assert.True(snapshot!.Ready);
        Assert.Empty(snapshot.ConnectedClientIds);
        Assert.True(store.TryGetServerSnapshot(1, out ServerPppSessionsSnapshot? serverSnap));
        Assert.False(serverSnap!.Succeeded);
        Assert.Empty(serverSnap.Names);
    }

    [Fact]
    public async Task RefreshAll_DoesNotMarkReadyWhenAllPollsFailWithoutCache()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 10, Name = "Company" });
        db.MikroTikServers.Add(Server(1, 10, active: true));
        db.Clients.Add(Client(11, 10, 1, "online-user"));
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        mikroTik
            .Setup(s => s.QueryActivePppSessionNamesByServerAsync(
                It.IsAny<IReadOnlyCollection<int>>(),
                It.IsAny<CancellationToken>(),
                It.IsAny<Func<PppActiveSessionQueryResult, CancellationToken, Task>?>()))
            .ReturnsAsync(
            [
                new PppActiveSessionQueryResult(1, [], Succeeded: false)
            ]);

        ClientLiveConnectionStore store = new();
        ClientLiveConnectionRefreshService sut = new(
            db,
            mikroTik.Object,
            store,
            Mock.Of<IServiceScopeFactory>(),
            new RadaTik.Services.SubscriberActivityService(db),
            NullLogger<ClientLiveConnectionRefreshService>.Instance);

        await sut.RefreshAllActiveServersAsync();

        Assert.True(store.TryGetCompanySnapshot(10, out CompanyLiveConnectionSnapshot? snapshot));
        Assert.False(snapshot!.Ready);
        Assert.Empty(snapshot.ConnectedClientIds);
    }

    [Fact]
    public void IsStale_RespectsSoftFreshnessAge()
    {
        CompanyLiveConnectionSnapshot fresh = new(
            10,
            [1],
            DateTimeOffset.UtcNow.AddSeconds(-2),
            Ready: true);
        CompanyLiveConnectionSnapshot stale = new(
            10,
            [1],
            DateTimeOffset.UtcNow.AddSeconds(-30),
            Ready: true);

        Assert.False(ClientLiveConnectionRefreshService.IsStale(fresh));
        Assert.True(ClientLiveConnectionRefreshService.IsStale(stale));
    }

    [Fact]
    public async Task RefreshAll_MarksReadyIncrementallyWhenCallbackFires()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 10, Name = "Company" });
        db.MikroTikServers.Add(Server(1, 10, active: true));
        db.Clients.Add(Client(11, 10, 1, "online-user"));
        await db.SaveChangesAsync();

        ClientLiveConnectionStore store = new();
        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        mikroTik
            .Setup(s => s.QueryActivePppSessionNamesByServerAsync(
                It.IsAny<IReadOnlyCollection<int>>(),
                It.IsAny<CancellationToken>(),
                It.IsAny<Func<PppActiveSessionQueryResult, CancellationToken, Task>?>()))
            .Returns<IReadOnlyCollection<int>, CancellationToken, Func<PppActiveSessionQueryResult, CancellationToken, Task>?>(
                async (_, ct, onCompleted) =>
                {
                    PppActiveSessionQueryResult result = new(1, ["online-user"], Succeeded: true);
                    if (onCompleted is not null)
                    {
                        await onCompleted(result, ct);
                    }

                    return new List<PppActiveSessionQueryResult> { result };
                });

        ClientLiveConnectionRefreshService sut = new(
            db,
            mikroTik.Object,
            store,
            Mock.Of<IServiceScopeFactory>(),
            new RadaTik.Services.SubscriberActivityService(db),
            NullLogger<ClientLiveConnectionRefreshService>.Instance);

        await sut.RefreshAllActiveServersAsync();

        Assert.True(store.TryGetCompanySnapshot(10, out CompanyLiveConnectionSnapshot? snapshot));
        Assert.True(snapshot!.Ready);
        Assert.Contains(11, snapshot.ConnectedClientIds);
    }

    private static MikroTikServer Server(int id, int networkId, bool active) => new()
    {
        Id = id,
        Name = $"s{id}",
        Host = $"10.0.0.{id}",
        Port = 8728,
        User = "api",
        Pass = "secret",
        NetworkId = networkId,
        IsActive = active
    };

    private static Client Client(int id, int networkId, int serverId, string userName) => new()
    {
        Id = id,
        Name = userName,
        UserName = userName,
        Password = "p",
        SID = id.ToString(),
        PhoneNumber = "0",
        ProfileId = 1,
        NetworkId = networkId,
        MikroTikServerId = serverId,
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
