using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Services.SystemAdmin;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class SystemAdminDashboardQueryServiceTests
{
    [Fact]
    public async Task GetDashboardStatsAsync_EmptyDb_ReturnsZeroTotals()
    {
        await using ApplicationDbContext db = CreateDb();
        SystemAdminDashboardQueryService sut = new(db);

        SystemAdminDashboardStats stats = await sut.GetDashboardStatsAsync();

        Assert.Equal(0, stats.TotalCompanies);
        Assert.Equal(0, stats.TotalMainNetworks);
        Assert.Equal(0, stats.TotalSubNetworks);
        Assert.Equal(0, stats.TotalClients);
        Assert.Equal(0, stats.TotalSectors);
        Assert.Equal(0, stats.TotalReceivers);
        Assert.Equal(0, stats.TotalServers);
        Assert.Equal(0, stats.ActiveCompanies);
        Assert.Equal(0, stats.FrozenCompanies);
        Assert.Equal(0, stats.UnderConstructionCompanies);
        Assert.Empty(stats.CompanyOverview);
        Assert.Empty(stats.ClientCountByCompany);
        Assert.Empty(stats.ClientCountByNetwork);
        Assert.Empty(stats.ClientCountByServer);
        Assert.Empty(stats.ClientCountBySector);
        Assert.Empty(stats.ClientCountByReceiver);
        Assert.Empty(stats.SectorCountByCompany);
        Assert.Empty(stats.SectorCountByNetwork);
        Assert.Empty(stats.SectorCountByServer);
        Assert.Empty(stats.ReceiverCountByCompany);
        Assert.Empty(stats.ReceiverCountByNetwork);
        Assert.Empty(stats.ReceiverCountByServer);
        Assert.Empty(stats.ReceiverCountBySector);
        Assert.Empty(stats.ServerCountByCompany);
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
