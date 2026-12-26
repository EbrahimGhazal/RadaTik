using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services.Notifications;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class UserNotificationInboxServiceTests
{
    [Fact]
    public async Task GetUnreadCountAsync_CountsOnlyUnread()
    {
        await using ApplicationDbContext db = CreateDb();
        db.UserNotifications.AddRange(
            Note(1, "u1", false),
            Note(2, "u1", true),
            Note(3, "u2", false));
        await db.SaveChangesAsync();

        UserNotificationInboxService sut = new(db);
        int count = await sut.GetUnreadCountAsync("u1");

        Assert.Equal(1, count);
    }

    [Fact]
    public async Task GetInboxPageAsync_PagesAndHonorsPageSize()
    {
        await using ApplicationDbContext db = CreateDb();
        db.UserNotifications.AddRange(Enumerable.Range(1, 30).Select(id => Note(id, "u1", false)));
        await db.SaveChangesAsync();

        UserNotificationInboxService sut = new(db);
        UserNotificationInboxPageData first = await sut.GetInboxPageAsync(new UserNotificationInboxQuery
        {
            UserId = "u1",
            UnreadOnly = true,
            Sort = "newest",
            Page = 1,
            PageSize = 5
        });
        UserNotificationInboxPageData second = await sut.GetInboxPageAsync(new UserNotificationInboxQuery
        {
            UserId = "u1",
            UnreadOnly = true,
            Sort = "newest",
            Page = 2,
            PageSize = 5
        });
        UserNotificationInboxPageData all = await sut.GetInboxPageAsync(new UserNotificationInboxQuery
        {
            UserId = "u1",
            UnreadOnly = true,
            Sort = "newest",
            Page = 1,
            PageSize = 0
        });

        Assert.Equal(30, first.FilteredCount);
        Assert.Equal(5, first.Rows.Count);
        Assert.Equal(6, first.TotalPages);
        Assert.Equal(1, first.Rows[0].Id);
        Assert.Equal(6, second.Rows[0].Id);
        Assert.Equal(5, second.Rows.Count);
        Assert.Equal(30, all.Rows.Count);
        Assert.Equal(1, all.TotalPages);
        Assert.Equal(0, all.PageSize);
    }

    [Fact]
    public async Task GetInboxPageAsync_SearchMatchesTitleMessageOrId()
    {
        await using ApplicationDbContext db = CreateDb();
        db.UserNotifications.AddRange(
            Note(1, "u1", false),
            Note(2, "u1", false),
            Note(3, "u1", false));
        await db.SaveChangesAsync();

        UserNotificationInboxService sut = new(db);
        UserNotificationInboxPageData byTitle = await sut.GetInboxPageAsync(new UserNotificationInboxQuery
        {
            UserId = "u1",
            UnreadOnly = true,
            Query = "t2",
            PageSize = 25
        });
        UserNotificationInboxPageData byId = await sut.GetInboxPageAsync(new UserNotificationInboxQuery
        {
            UserId = "u1",
            UnreadOnly = true,
            Query = "3",
            PageSize = 25
        });

        Assert.Equal(1, byTitle.FilteredCount);
        Assert.Equal(2, byTitle.Rows[0].Id);
        Assert.Equal("t2", byTitle.NormalizedQuery);
        Assert.Contains(byId.Rows, row => row.Id == 3);
    }

    [Fact]
    public async Task GetInboxPageAsync_WhenFilterKeepsRecentRows()
    {
        await using ApplicationDbContext db = CreateDb();
        db.UserNotifications.AddRange(
            Note(1, "u1", false, DateTime.UtcNow.AddDays(-40)),
            Note(2, "u1", false, DateTime.UtcNow.AddHours(-2)));
        await db.SaveChangesAsync();

        UserNotificationInboxService sut = new(db);
        UserNotificationInboxPageData recent = await sut.GetInboxPageAsync(new UserNotificationInboxQuery
        {
            UserId = "u1",
            UnreadOnly = true,
            When = "30d",
            PageSize = 25
        });

        Assert.Equal(1, recent.FilteredCount);
        Assert.Equal(2, recent.Rows[0].Id);
        Assert.Equal("30d", recent.NormalizedWhen);
    }

    [Fact]
    public async Task GetInboxPageAsync_ExcludeKeysHidesMatchingRows()
    {
        await using ApplicationDbContext db = CreateDb();
        db.UserNotifications.AddRange(
            Note(1, "u1", false),
            Note(2, "u1", false));
        await db.SaveChangesAsync();

        UserNotificationInboxService sut = new(db);
        UserNotificationInboxPageData page = await sut.GetInboxPageAsync(new UserNotificationInboxQuery
        {
            UserId = "u1",
            UnreadOnly = true,
            PageSize = 25,
            ExcludeKeys = ["k1"]
        });

        Assert.Equal(1, page.FilteredCount);
        Assert.Equal(2, page.Rows[0].Id);
    }

    [Fact]
    public async Task MarkReadManyAsync_MarksSelectedUnreadOnly()
    {
        await using ApplicationDbContext db = CreateDb();
        db.UserNotifications.AddRange(
            Note(1, "u1", false),
            Note(2, "u1", false),
            Note(3, "u1", true));
        await db.SaveChangesAsync();

        UserNotificationInboxService sut = new(db);
        UserNotificationMutationResult result = await sut.MarkReadManyAsync("u1", [1, 2, 3]);

        Assert.Equal(2, result.AffectedCount);
        Assert.Equal(0, await sut.GetUnreadCountAsync("u1"));
    }

    private static UserNotification Note(int id, string userId, bool isRead, DateTime? createdAt = null) => new()
    {
        Id = id,
        UserId = userId,
        Key = $"k{id}",
        Title = $"t{id}",
        Message = "m",
        Type = NotificationType.ClientTopUpSubmitted,
        IsRead = isRead,
        CreatedAt = createdAt ?? DateTime.UtcNow.AddMinutes(-id)
    };

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
