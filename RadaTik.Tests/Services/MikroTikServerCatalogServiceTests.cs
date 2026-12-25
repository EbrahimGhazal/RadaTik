using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services.MikroTik;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class MikroTikServerCatalogServiceTests
{
    [Fact]
    public async Task ListForNetworksAsync_FiltersByEffectiveNetwork()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.AddRange(
            new Network { Id = 1, Name = "A", Balance = 0 },
            new Network { Id = 2, Name = "B", Balance = 0 });
        db.MikroTikServers.AddRange(
            Server(10, 1, "s1"),
            Server(11, 2, "s2"));
        await db.SaveChangesAsync();

        MikroTikServerCatalogService sut = new(db);
        IReadOnlyList<MikroTikServer> rows = await sut.ListForNetworksAsync([1, 2], showAllNetworks: false, effectiveNetworkId: 1);

        Assert.Single(rows);
        Assert.Equal(10, rows[0].Id);
    }

    [Fact]
    public async Task DeactivateAsync_SetsInactive()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "A", Balance = 0 });
        db.MikroTikServers.Add(Server(5, 1, "s"));
        await db.SaveChangesAsync();

        MikroTikServerCatalogService sut = new(db);
        MikroTikServerDeactivateResult result = await sut.DeactivateAsync(5, 1);

        Assert.True(result.Success);
        Assert.False((await db.MikroTikServers.SingleAsync(s => s.Id == 5)).IsActive);
    }

    private static MikroTikServer Server(int id, int networkId, string name) => new()
    {
        Id = id,
        Name = name,
        Host = $"{name}.local",
        Port = 8728,
        User = "admin",
        Pass = "x",
        NetworkId = networkId,
        IsActive = true,
        CreatedAt = DateTime.Now,
        UpdatedAt = DateTime.Now
    };

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
