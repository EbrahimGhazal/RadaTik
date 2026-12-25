using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using Xunit;

namespace RadaTik.Tests.Helpers;

public class NetworkFreezeHelperTests
{
    private static ApplicationDbContext CreateContext()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }

    [Fact]
    public async Task IsNetworkOrCompanyFrozen_ReturnsTrue_WhenCompanyInactive()
    {
        await using ApplicationDbContext db = CreateContext();
        db.Networks.Add(new Network { Id = 1, Name = "Main", Status = NetworkStatus.Inactive });
        await db.SaveChangesAsync();

        Assert.True(await NetworkHelper.IsNetworkOrCompanyFrozenAsync(db, 1));
    }

    [Fact]
    public async Task IsNetworkOrCompanyFrozen_ReturnsTrue_WhenParentCompanyInactive()
    {
        await using ApplicationDbContext db = CreateContext();
        db.Networks.Add(new Network { Id = 1, Name = "Main", Status = NetworkStatus.Inactive });
        db.Networks.Add(new Network { Id = 2, Name = "Child", ParentNetworkId = 1, Status = NetworkStatus.Active });
        await db.SaveChangesAsync();

        Assert.True(await NetworkHelper.IsNetworkOrCompanyFrozenAsync(db, 2));
    }

    [Fact]
    public async Task IsUserCompanyFrozen_BlocksSubscriberOfFrozenCompany()
    {
        await using ApplicationDbContext db = CreateContext();
        db.Networks.Add(new Network { Id = 10, Name = "ISP", Status = NetworkStatus.Inactive });
        db.Clients.Add(new Client
        {
            Id = 5,
            Name = "Sub",
            UserName = "sub1",
            Password = "pass",
            SID = "123",
            PhoneNumber = "0999000000",
            ProfileId = 1,
            NetworkId = 10
        });
        await db.SaveChangesAsync();

        ApplicationUser user = new()
        {
            Id = "u1",
            UserName = "sub1",
            ClientId = 5
        };

        Assert.True(await NetworkHelper.IsUserCompanyFrozenAsync(db, user));
    }

    [Fact]
    public async Task IsUserCompanyFrozen_AllowsActiveCompanyStaff()
    {
        await using ApplicationDbContext db = CreateContext();
        db.Networks.Add(new Network { Id = 3, Name = "ActiveCo", Status = NetworkStatus.Active });
        await db.SaveChangesAsync();

        ApplicationUser user = new()
        {
            Id = "u2",
            UserName = "mgr",
            NetworkId = 3
        };

        Assert.False(await NetworkHelper.IsUserCompanyFrozenAsync(db, user));
    }
}
