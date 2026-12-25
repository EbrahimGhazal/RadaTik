using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;

namespace RadaTik.Services.MikroTikSync;

/// <summary>
/// طابور مزامنة MikroTik دائم: تُحفظ المهمة في SQL ثم تُستهلك من عامل الخلفية.
/// قناة الذاكرة للتنبيه فقط؛ المصدر الحقيقي هو جدول MikroTikSyncOutbox.
/// </summary>
public sealed class MikroTikSyncQueue : IMikroTikSyncQueue
{
    public const int MaxAttempts = 8;
    private static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan IdlePoll = TimeSpan.FromSeconds(2);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<MikroTikSyncQueue> _logger;
    private readonly Channel<bool> _wake = Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
    {
        FullMode = BoundedChannelFullMode.DropWrite,
        SingleReader = true,
        SingleWriter = false
    });
    private int _recovered;

    public MikroTikSyncQueue(IServiceScopeFactory scopeFactory, ILogger<MikroTikSyncQueue> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async ValueTask EnqueueAsync(MikroTikSyncJob job, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(job);

        using IServiceScope scope = _scopeFactory.CreateScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        DateTime now = DateTime.UtcNow;
        db.MikroTikSyncOutboxItems.Add(new MikroTikSyncOutboxItem
        {
            EntityType = job.EntityType,
            EntityId = job.EntityId,
            Action = job.Action,
            ServerId = job.ServerId,
            UserName = job.UserName,
            ProfileName = job.ProfileName,
            Status = MikroTikSyncOutboxStatus.Pending,
            CreatedAtUtc = now,
            AvailableAtUtc = now
        });
        await db.SaveChangesAsync(cancellationToken);
        _wake.Writer.TryWrite(true);
    }

    public async ValueTask<MikroTikSyncJob> DequeueAsync(CancellationToken cancellationToken = default)
    {
        await RecoverInterruptedAsync(cancellationToken);

        while (!cancellationToken.IsCancellationRequested)
        {
            MikroTikSyncJob? claimed = await TryClaimAsync(cancellationToken);
            if (claimed != null)
            {
                return claimed;
            }

            using CancellationTokenSource wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            wait.CancelAfter(IdlePoll);
            try
            {
                await _wake.Reader.ReadAsync(wait.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // مهلة الاستطلاع: أعد فحص الجدول للمهام المؤجلة أو المستعادة.
            }
        }

        throw new OperationCanceledException(cancellationToken);
    }

    public async ValueTask CompleteAsync(MikroTikSyncJob job, CancellationToken cancellationToken = default)
    {
        if (job.OutboxId <= 0)
        {
            return;
        }

        using IServiceScope scope = _scopeFactory.CreateScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        MikroTikSyncOutboxItem? item = await db.MikroTikSyncOutboxItems
            .FirstOrDefaultAsync(x => x.Id == job.OutboxId, cancellationToken);
        if (item == null)
        {
            return;
        }

        db.MikroTikSyncOutboxItems.Remove(item);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async ValueTask FailAsync(MikroTikSyncJob job, string error, CancellationToken cancellationToken = default)
    {
        if (job.OutboxId <= 0)
        {
            return;
        }

        using IServiceScope scope = _scopeFactory.CreateScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        MikroTikSyncOutboxItem? item = await db.MikroTikSyncOutboxItems
            .FirstOrDefaultAsync(x => x.Id == job.OutboxId, cancellationToken);
        if (item == null)
        {
            return;
        }

        string trimmed = string.IsNullOrWhiteSpace(error) ? "unknown" : error.Trim();
        if (trimmed.Length > 1000)
        {
            trimmed = trimmed[..1000];
        }

        item.LastError = trimmed;
        item.LockedUntilUtc = null;
        if (item.AttemptCount >= MaxAttempts)
        {
            item.Status = MikroTikSyncOutboxStatus.Failed;
            item.CompletedAtUtc = DateTime.UtcNow;
            _logger.LogError(
                "MikroTik sync job {OutboxId} failed permanently after {Attempts} attempts: {Error}",
                item.Id,
                item.AttemptCount,
                trimmed);
        }
        else
        {
            int delaySeconds = Math.Min(300, (int)Math.Pow(2, Math.Max(1, item.AttemptCount)));
            item.Status = MikroTikSyncOutboxStatus.Pending;
            item.AvailableAtUtc = DateTime.UtcNow.AddSeconds(delaySeconds);
            _logger.LogWarning(
                "MikroTik sync job {OutboxId} will retry in {Delay}s (attempt {Attempts}): {Error}",
                item.Id,
                delaySeconds,
                item.AttemptCount,
                trimmed);
        }

        await db.SaveChangesAsync(cancellationToken);
        _wake.Writer.TryWrite(true);
    }

    private async Task RecoverInterruptedAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _recovered, 1) == 1)
        {
            return;
        }

        using IServiceScope scope = _scopeFactory.CreateScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        DateTime now = DateTime.UtcNow;
        List<MikroTikSyncOutboxItem> interrupted = await db.MikroTikSyncOutboxItems
            .Where(x => x.Status == MikroTikSyncOutboxStatus.Processing)
            .ToListAsync(cancellationToken);

        foreach (MikroTikSyncOutboxItem item in interrupted)
        {
            item.Status = MikroTikSyncOutboxStatus.Pending;
            item.AvailableAtUtc = now;
            item.LockedUntilUtc = null;
        }

        DateTime cutoff = now.AddDays(-7);
        List<MikroTikSyncOutboxItem> staleSuccess = await db.MikroTikSyncOutboxItems
            .Where(x => x.Status == MikroTikSyncOutboxStatus.Succeeded && x.CompletedAtUtc < cutoff)
            .ToListAsync(cancellationToken);
        if (staleSuccess.Count > 0)
        {
            db.MikroTikSyncOutboxItems.RemoveRange(staleSuccess);
        }

        if (interrupted.Count > 0 || staleSuccess.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
            if (interrupted.Count > 0)
            {
                _logger.LogWarning("Restored {Count} interrupted MikroTik sync jobs after restart.", interrupted.Count);
            }
        }
    }

    private async Task<MikroTikSyncJob?> TryClaimAsync(CancellationToken cancellationToken)
    {
        using IServiceScope scope = _scopeFactory.CreateScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        DateTime now = DateTime.UtcNow;

        List<MikroTikSyncOutboxItem> expiredLocks = await db.MikroTikSyncOutboxItems
            .Where(x => x.Status == MikroTikSyncOutboxStatus.Processing
                && x.LockedUntilUtc != null
                && x.LockedUntilUtc < now)
            .ToListAsync(cancellationToken);
        foreach (MikroTikSyncOutboxItem expired in expiredLocks)
        {
            expired.Status = MikroTikSyncOutboxStatus.Pending;
            expired.LockedUntilUtc = null;
            expired.AvailableAtUtc = now;
        }

        MikroTikSyncOutboxItem? item = await db.MikroTikSyncOutboxItems
            .Where(x => x.Status == MikroTikSyncOutboxStatus.Pending && x.AvailableAtUtc <= now)
            .OrderBy(x => x.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (item == null)
        {
            if (expiredLocks.Count > 0)
            {
                await db.SaveChangesAsync(cancellationToken);
            }

            return null;
        }

        item.Status = MikroTikSyncOutboxStatus.Processing;
        item.AttemptCount += 1;
        item.LockedUntilUtc = now.Add(LockDuration);
        await db.SaveChangesAsync(cancellationToken);

        return new MikroTikSyncJob
        {
            OutboxId = item.Id,
            EntityType = item.EntityType,
            EntityId = item.EntityId,
            Action = item.Action,
            ServerId = item.ServerId,
            UserName = item.UserName,
            ProfileName = item.ProfileName
        };
    }
}
