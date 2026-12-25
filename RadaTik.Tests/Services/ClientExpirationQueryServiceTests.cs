using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services.Clients;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class ClientExpirationQueryServiceTests
{
    [Fact]
    public async Task BuildExpiredAccountsPageAsync_CountsActiveAndDisabled()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Profiles.Add(new Profile { Id = 1, Name = "P1", NetworkId = 2 });
        DateTime yesterday = DateTime.Now.Date.AddDays(-1);
        db.Clients.AddRange(
            Client(1, yesterday, true),
            Client(2, yesterday, false));
        await db.SaveChangesAsync();

        ClientExpirationQueryService sut = new(db);
        ClientExpiredAccountsPageModel page = await sut.BuildExpiredAccountsPageAsync(2);

        Assert.Equal(2, page.TotalExpired);
        Assert.Equal(1, page.ActiveExpired);
        Assert.Equal(1, page.DisabledExpired);
    }

    [Fact]
    public async Task BuildExpiringIn7DaysPageAsync_MatchesDashboardWindow()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Profiles.Add(new Profile { Id = 1, Name = "P1", NetworkId = 2 });
        DateTime now = DateTime.Now;
        db.Clients.AddRange(
            Client(1, now.AddDays(2), true),
            Client(2, now.AddDays(5), false),
            Client(3, now.AddDays(10), true),
            Client(4, now.AddDays(-1), true));
        await db.SaveChangesAsync();

        ClientExpirationQueryService sut = new(db);
        ClientExpiringSoonPageModel page = await sut.BuildExpiringIn7DaysPageAsync(2);

        Assert.Equal(2, page.TotalExpiring);
        Assert.Equal(7, page.HorizonDays);
        Assert.Contains(page.Accounts, c => c.Id == 1);
        Assert.Contains(page.Accounts, c => c.Id == 2);
        Assert.DoesNotContain(page.Accounts, c => c.Id == 3);
        Assert.DoesNotContain(page.Accounts, c => c.Id == 4);
    }

    private static Client Client(int id, DateTime expiration, bool isActive) => new()
    {
        Id = id,
        Name = $"c{id}",
        UserName = $"u{id}",
        Password = "p",
        SID = "1",
        PhoneNumber = "0",
        ProfileId = 1,
        NetworkId = 2,
        AccountExpirationDate = expiration,
        IsActive = isActive
    };

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
