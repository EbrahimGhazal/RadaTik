using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using RadaTik.Models;

namespace RadaTik.Services.Notifications;

/// <summary>يرسل إشعارات FCM بعد حفظ صفوف AppUserNotifications الجديدة.</summary>
public sealed class NativePushSaveChangesInterceptor : SaveChangesInterceptor
{
    private readonly INativePushQueue _queue;
    private readonly List<UserNotification> _pending = [];

    public NativePushSaveChangesInterceptor(INativePushQueue queue)
    {
        _queue = queue;
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Capture(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Capture(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        Enqueue(result);
        return result;
    }

    public override ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken cancellationToken = default)
    {
        Enqueue(result);
        return ValueTask.FromResult(result);
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        _pending.Clear();
    }

    public override Task SaveChangesFailedAsync(
        DbContextErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        _pending.Clear();
        return Task.CompletedTask;
    }

    private void Capture(DbContext? context)
    {
        _pending.Clear();
        if (context == null)
        {
            return;
        }

        foreach (var entry in context.ChangeTracker.Entries<UserNotification>())
        {
            if (entry.State == EntityState.Added)
            {
                _pending.Add(entry.Entity);
            }
        }
    }

    private void Enqueue(int result)
    {
        if (result <= 0)
        {
            _pending.Clear();
            return;
        }

        foreach (UserNotification notification in _pending)
        {
            if (notification.Id > 0)
            {
                // لا نربط الإرسال بإلغاء طلب HTTP حتى يصل التنبيه بعد حفظ الصف.
                _ = _queue.EnqueueAsync(notification.Id, CancellationToken.None);
            }
        }

        _pending.Clear();
    }
}
