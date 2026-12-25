using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services.ClientPortal;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class ClientPortalHomeQueryServiceTests
{
    [Fact]
    public async Task GetDashboardAsync_CountsPendingRequests_AndLiveTraffic()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Clients.AddRange(
            CreateClient(7, "ppp7"),
            CreateClient(8, "ppp8"));
        db.MaintenanceRequests.AddRange(
            new MaintenanceRequest
            {
                Id = 1,
                ClientId = 7,
                Type = MaintenanceType.NoInternet,
                Description = "d",
                Status = MaintenanceRequestStatus.Pending,
                RequestDate = DateTime.Now
            },
            new MaintenanceRequest
            {
                Id = 2,
                ClientId = 7,
                Type = MaintenanceType.SlowConnection,
                Description = "d",
                Status = MaintenanceRequestStatus.Completed,
                RequestDate = DateTime.Now
            },
            new MaintenanceRequest
            {
                Id = 3,
                ClientId = 8,
                Type = MaintenanceType.NoInternet,
                Description = "d",
                Status = MaintenanceRequestStatus.Pending,
                RequestDate = DateTime.Now
            });
        db.SpeedChangeRequests.AddRange(
            new SpeedChangeRequest
            {
                Id = 1,
                ClientId = 7,
                CurrentProfileId = 1,
                RequestedProfileId = 2,
                Status = SpeedChangeRequestStatus.Pending,
                RequestDate = DateTime.Now
            },
            new SpeedChangeRequest
            {
                Id = 2,
                ClientId = 7,
                CurrentProfileId = 1,
                RequestedProfileId = 3,
                Status = SpeedChangeRequestStatus.Approved,
                RequestDate = DateTime.Now
            });
        await db.SaveChangesAsync();

        Client client = new()
        {
            Id = 7,
            Name = "c",
            UserName = "ppp7",
            Password = "p",
            SID = "7",
            PhoneNumber = "0",
            IsActive = true,
            MikroTikServerId = 10,
            MikroTikServer = new MikroTikServer
            {
                Id = 10,
                Host = "10.0.0.1",
                Name = "mk",
                Port = 8728,
                User = "admin",
                Pass = "x",
                IsActive = true,
                NetworkId = 4
            }
        };

        ClientPortalHomeQueryService sut = new(db);
        ClientPortalHomeDashboardData data = await sut.GetDashboardAsync(client);

        Assert.Equal(1, data.PendingMaintenanceRequests);
        Assert.Equal(1, data.PendingSpeedChangeRequests);
        Assert.True(data.HasLiveTraffic);
        Assert.Equal(4, data.TrafficNetworkId);
        Assert.Equal(10, data.TrafficServerId);
        Assert.Equal("ppp7", data.TrafficPppUser);
    }

    [Fact]
    public async Task GetDashboardAsync_InactiveServer_NoLiveTraffic()
    {
        await using ApplicationDbContext db = CreateDb();
        Client client = new()
        {
            Id = 7,
            Name = "c",
            UserName = "ppp7",
            Password = "p",
            SID = "7",
            PhoneNumber = "0",
            IsActive = true,
            MikroTikServerId = 10,
            MikroTikServer = new MikroTikServer
            {
                Id = 10,
                Host = "10.0.0.1",
                Name = "mk",
                Port = 8728,
                User = "admin",
                Pass = "x",
                IsActive = false,
                NetworkId = 4
            }
        };

        ClientPortalHomeQueryService sut = new(db);
        ClientPortalHomeDashboardData data = await sut.GetDashboardAsync(client);

        Assert.False(data.HasLiveTraffic);
        Assert.Null(data.TrafficNetworkId);
        Assert.Equal("", data.TrafficPppUser);
    }

    private static Client CreateClient(int id, string userName) => new()
    {
        Id = id,
        Name = $"c{id}",
        UserName = userName,
        Password = "p",
        SID = id.ToString(),
        PhoneNumber = "0",
        IsActive = true,
        NetworkId = null
    };

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
