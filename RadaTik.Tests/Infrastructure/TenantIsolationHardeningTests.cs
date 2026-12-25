using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using Xunit;

namespace RadaTik.Tests.Infrastructure;

public sealed class TenantIsolationHardeningTests
{
    [Fact]
    public async Task TenantFilter_HidesNullNetworkClientsAndForeignPresence()
    {
        await using ApplicationDbContext db = CreateDb();
        Network networkA = new() { Name = "شبكة أ" };
        Network networkB = new() { Name = "شبكة ب" };
        db.Networks.AddRange(networkA, networkB);
        await db.SaveChangesAsync();

        MikroTikServer serverA = CreateServer("أ", networkA.Id);
        MikroTikServer serverB = CreateServer("ب", networkB.Id);
        db.MikroTikServers.AddRange(serverA, serverB);
        await db.SaveChangesAsync();

        Profile profileA = new() { Name = "باقة أ", NetworkId = networkA.Id, MikroTikServerId = serverA.Id };
        Profile profileB = new() { Name = "باقة ب", NetworkId = networkB.Id, MikroTikServerId = serverB.Id };
        db.Profiles.AddRange(profileA, profileB);
        await db.SaveChangesAsync();

        Client own = CreateClient("مشترك أ", "own-a", networkA.Id, profileA.Id);
        Client other = CreateClient("مشترك ب", "own-b", networkB.Id, profileB.Id);
        Client orphan = CreateClient("يتيم", "orphan", null, profileA.Id);
        db.Clients.AddRange(own, other, orphan);
        await db.SaveChangesAsync();

        db.ClientServerPresences.AddRange(
            new ClientServerPresence { ClientId = own.Id, MikroTikServerId = serverA.Id },
            new ClientServerPresence { ClientId = other.Id, MikroTikServerId = serverB.Id });
        await db.SaveChangesAsync();

        CurrentNetworkScope scope = new();
        scope.SetScope(isFilterActive: true, bypassAllNetworks: false, [networkA.Id]);
        db.ApplyNetworkScope(scope);

        List<string> visibleClients = await db.Clients.Select(c => c.UserName!).ToListAsync();
        Assert.Equal(["own-a"], visibleClients);

        List<int> visiblePresenceClients = await db.ClientServerPresences.Select(p => p.ClientId).ToListAsync();
        Assert.Equal([own.Id], visiblePresenceClients);
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }

    private static MikroTikServer CreateServer(string name, int networkId) => new()
    {
        Name = name,
        Host = "10.0.0.1",
        User = "api",
        Pass = "pwd",
        NetworkId = networkId
    };

    private static Client CreateClient(string name, string userName, int? networkId, int profileId) => new()
    {
        Name = name,
        UserName = userName,
        Password = "pwd",
        SID = "1234567890",
        PhoneNumber = "0999999999",
        ProfileId = profileId,
        NetworkId = networkId
    };
}
