using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services.Profiles;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class ProfileSubscriberVisibilityServiceTests
{
    [Fact]
    public async Task ToggleAsync_HidesThenShowsProfileInCurrentNetwork()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Profiles.Add(new Profile { Id = 11, Name = "10M", NetworkId = 2, IsVisibleToSubscriber = true });
        db.Profiles.Add(new Profile { Id = 12, Name = "20M", NetworkId = 3, IsVisibleToSubscriber = true });
        await db.SaveChangesAsync();

        ProfileSubscriberVisibilityService sut = new(db);

        ProfileSubscriberVisibilityResult hidden = await sut.ToggleAsync(2, 11);
        Assert.True(hidden.Success);
        Assert.False(hidden.Visible);
        Assert.False((await db.Profiles.SingleAsync(p => p.Id == 11)).IsVisibleToSubscriber);
        Assert.True((await db.Profiles.SingleAsync(p => p.Id == 12)).IsVisibleToSubscriber);

        ProfileSubscriberVisibilityResult shown = await sut.ToggleAsync(2, 11);
        Assert.True(shown.Success);
        Assert.True(shown.Visible);
        Assert.True((await db.Profiles.SingleAsync(p => p.Id == 11)).IsVisibleToSubscriber);
    }

    [Fact]
    public async Task ToggleAsync_RejectsProfileFromAnotherNetwork()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Profiles.Add(new Profile { Id = 21, Name = "30M", NetworkId = 9, IsVisibleToSubscriber = true });
        await db.SaveChangesAsync();

        ProfileSubscriberVisibilityService sut = new(db);
        ProfileSubscriberVisibilityResult result = await sut.ToggleAsync(2, 21);

        Assert.False(result.Success);
        Assert.True((await db.Profiles.SingleAsync(p => p.Id == 21)).IsVisibleToSubscriber);
    }

    [Fact]
    public async Task SetVisibilityAsync_UpdatesOnlySelectedProfilesInCurrentNetwork()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Profiles.Add(new Profile { Id = 31, Name = "A", NetworkId = 2, IsVisibleToSubscriber = true });
        db.Profiles.Add(new Profile { Id = 32, Name = "B", NetworkId = 2, IsVisibleToSubscriber = true });
        db.Profiles.Add(new Profile { Id = 33, Name = "C", NetworkId = 4, IsVisibleToSubscriber = true });
        await db.SaveChangesAsync();

        ProfileSubscriberVisibilityService sut = new(db);
        ProfileSubscriberVisibilityResult result = await sut.SetVisibilityAsync(2, [31, 33], visible: false);

        Assert.True(result.Success);
        Assert.Equal(1, result.UpdatedCount);
        Assert.False((await db.Profiles.SingleAsync(p => p.Id == 31)).IsVisibleToSubscriber);
        Assert.True((await db.Profiles.SingleAsync(p => p.Id == 32)).IsVisibleToSubscriber);
        Assert.True((await db.Profiles.SingleAsync(p => p.Id == 33)).IsVisibleToSubscriber);
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
