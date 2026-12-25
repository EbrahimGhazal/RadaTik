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

    private static UserNotification Note(int id, string userId, bool isRead) => new()
    {
        Id = id,
        UserId = userId,
        Title = $"t{id}",
        Message = "m",
        Type = NotificationType.ClientTopUpSubmitted,
        IsRead = isRead,
        CreatedAt = DateTime.UtcNow.AddMinutes(-id)
    };

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
