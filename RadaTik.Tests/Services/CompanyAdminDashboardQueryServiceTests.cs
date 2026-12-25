using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services.Dashboard;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class CompanyAdminDashboardQueryServiceTests
{
    [Fact]
    public async Task GetIndexSnapshotAsync_ReturnsCountsForNetworkWithOneClient()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 10, Name = "Net-A" });
        db.Profiles.Add(new Profile
        {
            Id = 1,
            Name = "20Mbps",
            NetworkId = 10,
            DownloadSpeed = 20,
            DownloadSpeedUnit = SpeedUnit.Mbps,
            Price = 50m,
            BillingCycle = BillingCycle.Monthly,
            IsActive = true
        });
        db.Clients.Add(new Client
        {
            Id = 1,
            Name = "مشترك واحد",
            UserName = "client-1",
            Password = "p",
            SID = "100",
            PhoneNumber = "0",
            NetworkId = 10,
            ProfileId = 1,
            IsActive = true,
            CreatedDate = DateTime.Now
        });
        await db.SaveChangesAsync();

        CompanyAdminDashboardQueryService sut = new(db);

        CompanyAdminDashboardSnapshot snapshot = await sut.GetIndexSnapshotAsync(10);

        Assert.Equal(1, snapshot.TotalClients);
        Assert.Equal(1, snapshot.ActiveClients);
        Assert.Equal(0, snapshot.InactiveClients);
        Assert.Equal(0, snapshot.TotalSectors);
        Assert.Equal(0, snapshot.TotalReceivers);
        Assert.Equal(0, snapshot.TotalServers);
        Assert.Equal(1, snapshot.NewClientsThisMonth);
        Assert.Equal(0, snapshot.ClientsChangePercent);
        Assert.Single(snapshot.RecentClients);
        Assert.Equal("مشترك واحد", snapshot.RecentClients[0].Name);
        Assert.Equal(1, snapshot.PlanUsage.TotalSubscribers);
        Assert.Contains(snapshot.PlanUsage.Nodes, n => n.Name == "20Mbps" && n.Subscribers == 1);
    }

    [Fact]
    public async Task GetOperationsSnapshotAsync_ReturnsZeroPendingForEmptyNetwork()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 10, Name = "Net-A" });
        db.Clients.Add(new Client
        {
            Id = 1,
            Name = "A",
            UserName = "a",
            Password = "p",
            SID = "1",
            PhoneNumber = "0",
            NetworkId = 10,
            ProfileId = 1,
            IsActive = true,
            AccountExpirationDate = DateTime.Now.AddDays(-1)
        });
        await db.SaveChangesAsync();

        CompanyAdminDashboardQueryService sut = new(db);

        CompanyAdminOperationsSnapshot ops = await sut.GetOperationsSnapshotAsync(10);

        Assert.Equal(1, ops.ExpiredSubscriptions);
        Assert.Equal(0, ops.ExpiringInWeek);
        Assert.Equal(0, ops.PendingRequests);
        Assert.Equal(0, ops.PendingEmployeeApprovals);
        Assert.Equal(0, ops.PendingRenewalRequests);
        Assert.Equal(0, ops.PendingClientTopUps);
    }

    [Fact]
    public async Task ExpirationCounts_MatchDashboardAndOperations_ForTodayBoundary()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 10, Name = "Net-A" });
        DateTime today = RadaTik.Helpers.AppClock.Today;
        db.Clients.Add(new Client
        {
            Id = 1,
            Name = "Expired",
            UserName = "expired",
            Password = "p",
            SID = "1",
            PhoneNumber = "0",
            NetworkId = 10,
            ProfileId = 1,
            IsActive = true,
            AccountExpirationDate = today.AddDays(-1)
        });
        db.Clients.Add(new Client
        {
            Id = 2,
            Name = "ExpiresToday",
            UserName = "today",
            Password = "p",
            SID = "2",
            PhoneNumber = "0",
            NetworkId = 10,
            ProfileId = 1,
            IsActive = true,
            AccountExpirationDate = today
        });
        await db.SaveChangesAsync();

        CompanyAdminDashboardQueryService sut = new(db);
        CompanyAdminDashboardSnapshot snapshot = await sut.GetIndexSnapshotAsync(10);
        CompanyAdminOperationsSnapshot ops = await sut.GetOperationsSnapshotAsync(10);

        Assert.Equal(1, snapshot.ExpiredSubscriptions);
        Assert.Equal(1, snapshot.ExpiringInWeek);
        Assert.Equal(snapshot.ExpiredSubscriptions, ops.ExpiredSubscriptions);
        Assert.Equal(snapshot.ExpiringInWeek, ops.ExpiringInWeek);
    }

    [Fact]
    public async Task GetIndexSnapshotAsync_CountsOpenUnassignedAndOverdueMaintenance()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 10, Name = "Net-A" });
        db.Clients.Add(new Client
        {
            Id = 1,
            Name = "A",
            UserName = "a",
            Password = "p",
            SID = "1",
            PhoneNumber = "0",
            NetworkId = 10,
            ProfileId = 1,
            IsActive = true
        });
        DateTime today = RadaTik.Helpers.AppClock.Today;
        db.MaintenanceRequests.AddRange(
            new MaintenanceRequest
            {
                Id = 1,
                ClientId = 1,
                Type = MaintenanceType.SlowConnection,
                Description = "unassigned overdue",
                AssignedToId = null,
                Status = MaintenanceRequestStatus.Accepted,
                ScheduledVisitDate = today.AddDays(-1)
            },
            new MaintenanceRequest
            {
                Id = 2,
                ClientId = 1,
                Type = MaintenanceType.NoInternet,
                Description = "assigned later",
                AssignedToId = "tech-1",
                Status = MaintenanceRequestStatus.InProgress,
                ScheduledVisitDate = today.AddDays(2)
            },
            new MaintenanceRequest
            {
                Id = 3,
                ClientId = 1,
                Type = MaintenanceType.Other,
                Description = "completed",
                AssignedToId = null,
                Status = MaintenanceRequestStatus.Completed,
                ScheduledVisitDate = today.AddDays(-3)
            });
        await db.SaveChangesAsync();

        CompanyAdminDashboardQueryService sut = new(db);
        CompanyAdminDashboardSnapshot snapshot = await sut.GetIndexSnapshotAsync(10);

        Assert.Equal(1, snapshot.UnassignedMaintenanceCount);
        Assert.Equal(1, snapshot.OverdueMaintenanceCount);
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
