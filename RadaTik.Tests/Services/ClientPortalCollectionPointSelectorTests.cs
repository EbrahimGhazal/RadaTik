using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services.Clients;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class ClientPortalCollectionPointSelectorTests
{
    [Fact]
    public async Task QueryEligibleAccounts_IncludesStandaloneAndCompanyScope()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.AddRange(
            new Network { Id = 10, Name = "Company" },
            new Network { Id = 11, Name = "Branch", ParentNetworkId = 10 },
            new Network { Id = 99, Name = "Other" });

        db.Users.AddRange(
            User("cp-standalone", null),
            User("cp-parent", 10),
            User("cp-branch", 11),
            User("cp-other", 99),
            User("cp-inactive", null, isActive: false));

        db.CollectionPointAccounts.AddRange(
            new CollectionPointAccount { Id = 1, UserId = "cp-standalone", NetworkId = null },
            new CollectionPointAccount { Id = 2, UserId = "cp-parent", NetworkId = 10 },
            new CollectionPointAccount { Id = 3, UserId = "cp-branch", NetworkId = 11 },
            new CollectionPointAccount { Id = 4, UserId = "cp-other", NetworkId = 99 },
            new CollectionPointAccount { Id = 5, UserId = "cp-inactive", NetworkId = null });
        await db.SaveChangesAsync();

        List<int> scope = await ClientPortalCollectionPointSelector.GetEligibleNetworkScopeIdsAsync(db, 11);
        int[] ids = await ClientPortalCollectionPointSelector.QueryEligibleAccounts(db, scope)
            .Select(a => a.Id)
            .OrderBy(id => id)
            .ToArrayAsync();

        Assert.Equal([1, 2, 3], ids);
    }

    [Fact]
    public async Task IsEligibleAccountAsync_AllowsStandaloneForAnyClientNetwork()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 10, Name = "Company" });
        db.Users.Add(User("cp-1", null));
        db.CollectionPointAccounts.Add(new CollectionPointAccount
        {
            Id = 7,
            UserId = "cp-1",
            NetworkId = null
        });
        await db.SaveChangesAsync();

        Assert.True(await ClientPortalCollectionPointSelector.IsEligibleAccountAsync(db, 7, 10));
    }

    private static ApplicationUser User(string id, int? networkId, bool isActive = true) =>
        new()
        {
            Id = id,
            UserName = id,
            NormalizedUserName = id.ToUpperInvariant(),
            Email = id + "@t.com",
            NormalizedEmail = (id + "@t.com").ToUpperInvariant(),
            FullName = id,
            NetworkId = networkId,
            IsActive = isActive,
            SecurityStamp = Guid.NewGuid().ToString("N")
        };

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase("cp-select-" + Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
