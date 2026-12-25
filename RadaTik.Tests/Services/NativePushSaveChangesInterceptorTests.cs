using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services.Notifications;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class NativePushSaveChangesInterceptorTests
{
    [Fact]
    public async Task SavedChanges_EnqueuesNewUserNotification()
    {
        RecordingQueue queue = new();
        NativePushSaveChangesInterceptor interceptor = new(queue);
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"native-push-{Guid.NewGuid():N}")
            .AddInterceptors(interceptor)
            .Options;

        await using ApplicationDbContext db = new(options);
        db.UserNotifications.Add(new UserNotification
        {
            Key = "push-test-1",
            UserId = "user-1",
            Title = "تنبيه",
            Message = "رسالة للمشترك",
            Type = NotificationType.SubscriptionExpiring
        });

        await db.SaveChangesAsync();

        int id = Assert.Single(queue.Ids);
        Assert.True(id > 0);
    }

    [Fact]
    public async Task SavedChanges_IgnoresNotificationUpdates()
    {
        RecordingQueue queue = new();
        NativePushSaveChangesInterceptor interceptor = new(queue);
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"native-push-update-{Guid.NewGuid():N}")
            .AddInterceptors(interceptor)
            .Options;

        await using ApplicationDbContext db = new(options);
        UserNotification notification = new()
        {
            Key = "push-test-2",
            UserId = "user-1",
            Title = "تنبيه",
            Message = "رسالة",
            Type = NotificationType.SubscriptionExpiring
        };
        db.UserNotifications.Add(notification);
        await db.SaveChangesAsync();
        queue.Ids.Clear();

        notification.IsRead = true;
        await db.SaveChangesAsync();

        Assert.Empty(queue.Ids);
    }

    private sealed class RecordingQueue : INativePushQueue
    {
        public List<int> Ids { get; } = [];

        public ValueTask EnqueueAsync(int notificationId, CancellationToken cancellationToken = default)
        {
            Ids.Add(notificationId);
            return ValueTask.CompletedTask;
        }

        public ValueTask<int> DequeueAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(0);
    }
}
