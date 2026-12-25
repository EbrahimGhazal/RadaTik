using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services.MikroTik;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class MikroTikServerDeleteServiceTests
{
    [Fact]
    public async Task DeleteAsync_RemovesServerAndOwnedProfilesWhenNoClientsOrSectors()
    {
        await using ApplicationDbContext db = CreateDb();
        db.MikroTikServers.Add(new MikroTikServer
        {
            Id = 5,
            Name = "Tower",
            Host = "1.1.1.1",
            User = "admin",
            Pass = "x",
            NetworkId = 2
        });
        db.Profiles.Add(new Profile { Id = 10, Name = "10M", NetworkId = 2, MikroTikServerId = 5 });
        db.MikroTikInterfaceCatalogEntries.Add(new MikroTikInterfaceCatalogEntry
        {
            MikroTikServerId = 5,
            NetworkId = 2,
            InterfaceName = "ether1",
            Type = "ether"
        });
        db.ClientServerPresences.Add(new ClientServerPresence
        {
            ClientId = 99,
            MikroTikServerId = 5,
            Role = ClientServerPresenceRole.Standby
        });
        await db.SaveChangesAsync();

        MikroTikServerDeleteResult result = await new MikroTikServerDeleteService(db).DeleteAsync(5, 2);

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Empty(db.MikroTikServers.ToList());
        Assert.Empty(db.Profiles.ToList());
        Assert.Empty(db.MikroTikInterfaceCatalogEntries.ToList());
        Assert.Empty(db.ClientServerPresences.ToList());
    }

    [Fact]
    public async Task DeleteAsync_BlocksWhenClientsAreAssigned()
    {
        await using ApplicationDbContext db = CreateDb();
        db.MikroTikServers.Add(new MikroTikServer
        {
            Id = 5,
            Name = "Tower",
            Host = "1.1.1.1",
            User = "admin",
            Pass = "x",
            NetworkId = 2
        });
        db.Profiles.Add(new Profile { Id = 10, Name = "10M", NetworkId = 2, MikroTikServerId = 5 });
        db.Clients.Add(new Client
        {
            Id = 1,
            Name = "Ali",
            SID = "1",
            UserName = "ali",
            Password = "p",
            PhoneNumber = "0999",
            ProfileId = 10,
            MikroTikServerId = 5,
            NetworkId = 2
        });
        await db.SaveChangesAsync();

        MikroTikServerDeleteResult result = await new MikroTikServerDeleteService(db).DeleteAsync(5, 2);

        Assert.False(result.Succeeded);
        Assert.Contains("مشترك", result.ErrorMessage);
        Assert.Single(db.MikroTikServers.ToList());
    }

    [Fact]
    public async Task RemapProfilesToServerAsync_MovesClientsToMatchingTargetProfileThenAllowsDelete()
    {
        await using ApplicationDbContext db = CreateDb();
        db.MikroTikServers.AddRange(
            new MikroTikServer { Id = 5, Name = "Old", Host = "1.1.1.1", User = "admin", Pass = "x", NetworkId = 2 },
            new MikroTikServer { Id = 8, Name = "New", Host = "2.2.2.2", User = "admin", Pass = "x", NetworkId = 2 });
        db.Profiles.AddRange(
            new Profile { Id = 10, Name = "10M", NetworkId = 2, MikroTikServerId = 5, DownloadSpeed = 10 },
            new Profile { Id = 20, Name = "10M", NetworkId = 2, MikroTikServerId = 8, DownloadSpeed = 10 });
        db.Clients.Add(new Client
        {
            Id = 1,
            Name = "Ali",
            SID = "1",
            UserName = "ali",
            Password = "p",
            PhoneNumber = "0999",
            ProfileId = 10,
            MikroTikServerId = 8,
            NetworkId = 2
        });
        await db.SaveChangesAsync();

        MikroTikServerDeleteService sut = new(db);
        MikroTikServerDeleteResult remap = await sut.RemapProfilesToServerAsync(5, 8, 2);
        Assert.True(remap.Succeeded, remap.ErrorMessage);
        Assert.Equal(20, db.Clients.Single().ProfileId);

        MikroTikServerDeleteResult delete = await sut.DeleteAsync(5, 2);
        Assert.True(delete.Succeeded, delete.ErrorMessage);
        Assert.DoesNotContain(db.MikroTikServers.ToList(), s => s.Id == 5);
        Assert.Single(db.Clients.ToList());
    }

    [Fact]
    public async Task RemapProfilesToServerAsync_ClonesProfileWhenTargetHasNoMatch()
    {
        await using ApplicationDbContext db = CreateDb();
        db.MikroTikServers.AddRange(
            new MikroTikServer { Id = 5, Name = "Old", Host = "1.1.1.1", User = "admin", Pass = "x", NetworkId = 2 },
            new MikroTikServer { Id = 8, Name = "New", Host = "2.2.2.2", User = "admin", Pass = "x", NetworkId = 2 });
        db.Profiles.Add(new Profile { Id = 10, Name = "20M", NetworkId = 2, MikroTikServerId = 5, DownloadSpeed = 20, Price = 15 });
        db.Clients.Add(new Client
        {
            Id = 1,
            Name = "Ali",
            SID = "1",
            UserName = "ali",
            Password = "p",
            PhoneNumber = "0999",
            ProfileId = 10,
            NetworkId = 2
        });
        await db.SaveChangesAsync();

        MikroTikServerDeleteResult remap = await new MikroTikServerDeleteService(db).RemapProfilesToServerAsync(5, 8, 2);

        Assert.True(remap.Succeeded, remap.ErrorMessage);
        Profile cloned = Assert.Single(db.Profiles.Where(p => p.MikroTikServerId == 8));
        Assert.Equal("20M", cloned.Name);
        Assert.Equal(cloned.Id, db.Clients.Single().ProfileId);
    }

    [Fact]
    public async Task DeleteAsync_BlocksWhenSectorsExist()
    {
        await using ApplicationDbContext db = CreateDb();
        db.MikroTikServers.Add(new MikroTikServer
        {
            Id = 5,
            Name = "Tower",
            Host = "1.1.1.1",
            User = "admin",
            Pass = "x",
            NetworkId = 2
        });
        db.Sectors.Add(new Sector
        {
            Id = 1,
            Name = "S1",
            IPAddress = "10.0.0.1",
            NetworkMask = "255.255.255.0",
            MikroTikServerId = 5,
            NetworkId = 2
        });
        await db.SaveChangesAsync();

        MikroTikServerDeleteResult result = await new MikroTikServerDeleteService(db).DeleteAsync(5, 2);

        Assert.False(result.Succeeded);
        Assert.Contains("قطاع", result.ErrorMessage);
        Assert.Single(db.MikroTikServers.ToList());
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options);
    }
}
