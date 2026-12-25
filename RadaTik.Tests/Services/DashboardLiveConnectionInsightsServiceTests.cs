using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services.Clients;
using RadaTik.Services.Dashboard;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class DashboardLiveConnectionInsightsServiceTests
{
    [Fact]
    public async Task GetAsync_ComputesOverallAndPerServerCountsIncludingInactive()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 2, Name = "Branch", ParentNetworkId = 1 });
        db.MikroTikServers.AddRange(
            new MikroTikServer { Id = 10, Name = "Tower-A", Host = "1.1.1.1", User = "admin", Pass = "x", NetworkId = 2, IsActive = true },
            new MikroTikServer { Id = 11, Name = "Tower-B", Host = "1.1.1.2", User = "admin", Pass = "x", NetworkId = 2, IsActive = true });
        DateTime now = DateTime.UtcNow;
        db.Clients.AddRange(
            new Client
            {
                Id = 1,
                Name = "A",
                UserName = "user-a",
                Password = "p",
                SID = "1",
                PhoneNumber = "0",
                NetworkId = 2,
                MikroTikServerId = 10,
                IsActive = true,
                LastSeenOnlineUtc = now
            },
            new Client
            {
                Id = 2,
                Name = "B",
                UserName = "user-b",
                Password = "p",
                SID = "2",
                PhoneNumber = "0",
                NetworkId = 2,
                MikroTikServerId = 10,
                IsActive = true,
                LastSeenOnlineUtc = now.AddDays(-2.5)
            },
            new Client
            {
                Id = 3,
                Name = "C",
                UserName = "user-c",
                Password = "p",
                SID = "3",
                PhoneNumber = "0",
                NetworkId = 2,
                MikroTikServerId = 11,
                IsActive = true,
                LastSeenOnlineUtc = now
            },
            new Client
            {
                Id = 4,
                Name = "D",
                UserName = "user-d",
                Password = "p",
                SID = "4",
                PhoneNumber = "0",
                NetworkId = 2,
                MikroTikServerId = 10,
                IsActive = false
            },
            new Client
            {
                Id = 5,
                Name = "E",
                UserName = "user-e",
                Password = "p",
                SID = "5",
                PhoneNumber = "0",
                NetworkId = 2,
                MikroTikServerId = 11,
                IsActive = true,
                LastSeenOnlineUtc = null
            });
        await db.SaveChangesAsync();

        Mock<IClientLiveConnectionStore> store = new();
        store.Setup(s => s.TryGetCompanySnapshot(1, out It.Ref<CompanyLiveConnectionSnapshot?>.IsAny))
            .Returns((int _, out CompanyLiveConnectionSnapshot? snap) =>
            {
                snap = new CompanyLiveConnectionSnapshot(
                    1,
                    [1, 3],
                    DateTimeOffset.UtcNow,
                    Ready: true);
                return true;
            });
        store.Setup(s => s.GetUsableSessionNames(It.IsAny<IEnumerable<int>>()))
            .Returns(new Dictionary<int, IReadOnlyCollection<string>>
            {
                [10] = new[] { "user-a" },
                [11] = new[] { "user-c" }
            });
        store.Setup(s => s.TryGetServerSnapshot(10, out It.Ref<ServerPppSessionsSnapshot?>.IsAny))
            .Returns((int _, out ServerPppSessionsSnapshot? snap) =>
            {
                snap = new ServerPppSessionsSnapshot(10, ["user-a"], DateTimeOffset.UtcNow, Succeeded: true, LastFailureAt: null);
                return true;
            });
        store.Setup(s => s.TryGetServerSnapshot(11, out It.Ref<ServerPppSessionsSnapshot?>.IsAny))
            .Returns((int _, out ServerPppSessionsSnapshot? snap) =>
            {
                snap = new ServerPppSessionsSnapshot(11, ["user-c"], DateTimeOffset.UtcNow, Succeeded: true, LastFailureAt: null);
                return true;
            });

        Mock<IClientLiveConnectionRefreshService> refresh = new();
        Mock<IServiceScopeFactory> scopeFactory = new();
        DashboardLiveConnectionInsightsService sut = new(
            db,
            store.Object,
            refresh.Object,
            scopeFactory.Object,
            NullLogger<DashboardLiveConnectionInsightsService>.Instance);

        DashboardLiveConnectionInsights insights = await sut.GetAsync(2);

        Assert.True(insights.Ready);
        Assert.Equal(5, insights.TotalClients);
        Assert.Equal(2, insights.ConnectedClients);
        Assert.Equal(2, insights.DisconnectedClients);
        Assert.Equal(1, insights.InactiveClients);
        Assert.Equal(1, insights.OfflineOver1Day);
        Assert.Equal(1, insights.OfflineOver2Days);
        Assert.Equal(0, insights.OfflineOver3Days);
        Assert.Equal(1, insights.OfflineUnknownDuration);

        DashboardServerLiveConnectionInsight towerA = Assert.Single(insights.Servers, s => s.ServerId == 10);
        Assert.Equal(3, towerA.TotalClients);
        Assert.Equal(1, towerA.ConnectedClients);
        Assert.Equal(1, towerA.DisconnectedClients);
        Assert.Equal(1, towerA.InactiveClients);
        Assert.True(towerA.Reachable);

        DashboardServerLiveConnectionInsight towerB = Assert.Single(insights.Servers, s => s.ServerId == 11);
        Assert.Equal(2, towerB.TotalClients);
        Assert.Equal(1, towerB.ConnectedClients);
        Assert.Equal(1, towerB.DisconnectedClients);
        Assert.Equal(0, towerB.InactiveClients);
        Assert.True(towerB.Reachable);
    }

    [Fact]
    public async Task GetAsync_MarksOfflineServerUnreachableWithZeroConnected()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 2, Name = "Branch", ParentNetworkId = 1 });
        db.MikroTikServers.Add(
            new MikroTikServer { Id = 10, Name = "Down-Tower", Host = "1.1.1.1", User = "admin", Pass = "x", NetworkId = 2, IsActive = true });
        db.Clients.Add(
            new Client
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
        await db.SaveChangesAsync();

        Mock<IClientLiveConnectionStore> store = new();
        store.Setup(s => s.TryGetCompanySnapshot(1, out It.Ref<CompanyLiveConnectionSnapshot?>.IsAny))
            .Returns((int _, out CompanyLiveConnectionSnapshot? snap) =>
            {
                snap = new CompanyLiveConnectionSnapshot(
                    1,
                    [],
                    DateTimeOffset.UtcNow,
                    Ready: true);
                return true;
            });
        store.Setup(s => s.GetUsableSessionNames(It.IsAny<IEnumerable<int>>()))
            .Returns(new Dictionary<int, IReadOnlyCollection<string>>());
        store.Setup(s => s.TryGetServerSnapshot(10, out It.Ref<ServerPppSessionsSnapshot?>.IsAny))
            .Returns((int _, out ServerPppSessionsSnapshot? snap) =>
            {
                snap = new ServerPppSessionsSnapshot(10, [], DateTimeOffset.UtcNow, Succeeded: false, LastFailureAt: DateTimeOffset.UtcNow);
                return true;
            });

        DashboardLiveConnectionInsightsService sut = new(
            db,
            store.Object,
            Mock.Of<IClientLiveConnectionRefreshService>(),
            Mock.Of<IServiceScopeFactory>(),
            NullLogger<DashboardLiveConnectionInsightsService>.Instance);

        DashboardLiveConnectionInsights insights = await sut.GetAsync(2);

        Assert.Equal(0, insights.ConnectedClients);
        Assert.Equal(1, insights.DisconnectedClients);
        DashboardServerLiveConnectionInsight tower = Assert.Single(insights.Servers);
        Assert.False(tower.Reachable);
        Assert.Equal(0, tower.ConnectedClients);
        Assert.Equal(1, tower.DisconnectedClients);
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
