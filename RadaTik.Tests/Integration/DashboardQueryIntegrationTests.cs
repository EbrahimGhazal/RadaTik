using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services.Dashboard;
using RadaTik.Services.SystemAdmin;
using Xunit;

namespace RadaTik.Tests.Integration;

public sealed class DashboardQueryIntegrationTests
{
    [Fact]
    public async Task CompanyAdmin_IndexSnapshot_ReflectsSeededClient()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 7, Name = "Co" });
        db.Clients.Add(new Client
        {
            Id = 1,
            Name = "A",
            UserName = "a",
            Password = "p",
            SID = "1234567890",
            PhoneNumber = "099",
            NetworkId = 7,
            IsActive = true,
            CreatedDate = DateTime.Now
        });
        await db.SaveChangesAsync();

        CompanyAdminDashboardQueryService sut = new(db);
        CompanyAdminDashboardSnapshot snap = await sut.GetIndexSnapshotAsync(7);

        Assert.Equal(1, snap.TotalClients);
        Assert.Equal(1, snap.ActiveClients);
        Assert.Equal(0, snap.InactiveClients);
    }

    [Fact]
    public async Task SystemAdmin_EmptyDb_TotalsAreZero()
    {
        await using ApplicationDbContext db = CreateDb();
        SystemAdminDashboardQueryService sut = new(db);
        SystemAdminDashboardStats stats = await sut.GetDashboardStatsAsync();
        Assert.Equal(0, stats.TotalCompanies);
        Assert.Equal(0, stats.TotalClients);
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
