using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services.MikroTik;
using RadaTik.Services.NetworkAccess;
using Xunit;

namespace RadaTik.Tests.Services.NetworkAccess;

public sealed class NetworkAccessServiceTests
{
    [Fact]
    public async Task CreateSubnetAndAllocate_StayInsideCompanyNetwork()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 4, Name = "شركة" });
        await db.SaveChangesAsync();

        NetworkAccessService service = new(db, null!, NullLogger<NetworkAccessService>.Instance);
        NetworkAccessOperationResult created = await service.CreateSubnetAsync(4, "إدارة", "10.20.0.8/29", "10.20.0.9", 10, null);
        Assert.True(created.Success);

        int subnetId = await db.IpamSubnets.Select(s => s.Id).SingleAsync();
        NetworkAccessOperationResult allocated = await service.AllocateAsync(4, subnetId, null, "برج", null, null);
        Assert.True(allocated.Success);
        Assert.Equal("10.20.0.10", await db.IpamAllocations.Select(a => a.Address).SingleAsync());

        NetworkAccessOperationResult otherCompany = await service.DeleteSubnetAsync(9, subnetId);
        Assert.False(otherCompany.Success);
        Assert.Equal(1, await db.IpamSubnets.CountAsync());
    }

    [Fact]
    public async Task SaveRadiusEndpoint_DoesNotStorePlainSecret()
    {
        await using ApplicationDbContext db = CreateDb();
        NetworkAccessService service = new(db, null!, NullLogger<NetworkAccessService>.Instance);

        NetworkAccessOperationResult saved = await service.SaveRadiusEndpointAsync(
            4, "رئيسي", "10.0.0.8", 1812, 1813, "shared-secret", null);

        Assert.True(saved.Success);
        string? stored = await db.RadiusEndpoints.Select(e => e.SecretProtected).SingleAsync();
        Assert.False(string.IsNullOrWhiteSpace(stored));
        Assert.DoesNotContain("shared-secret", stored);
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
