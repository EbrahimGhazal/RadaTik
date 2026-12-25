using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RadaTik.Data;
using RadaTik.Models;

namespace RadaTik.Services.Traffic;

/// <summary>
/// Purges expired / junk traffic samples and downsamples older fine-grained rows to hourly averages.
/// </summary>
public sealed class TrafficRetentionPurgeWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptionsMonitor<TrafficMonitoringOptions> _options;
    private readonly ILogger<TrafficRetentionPurgeWorker> _logger;

    public TrafficRetentionPurgeWorker(
        IServiceScopeFactory scopeFactory,
        IOptionsMonitor<TrafficMonitoringOptions> options,
        ILogger<TrafficRetentionPurgeWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(45), stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await PurgeAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Traffic retention purge failed.");
            }

            TrafficMonitoringOptions opts = _options.CurrentValue;
            int minutes = Math.Clamp(
                opts.RetentionPurgeIntervalMinutes <= 0 ? 60 : opts.RetentionPurgeIntervalMinutes,
                5,
                24 * 60);
            try
            {
                await Task.Delay(TimeSpan.FromMinutes(minutes), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task PurgeAsync(CancellationToken cancellationToken)
    {
        using IServiceScope scope = _scopeFactory.CreateScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        TrafficMonitoringOptions opts = _options.CurrentValue;
        int retentionDays = Math.Clamp(opts.StatsRetentionDays <= 0 ? 120 : opts.StatsRetentionDays, 7, 3650);
        int downsampleAfterDays = Math.Clamp(opts.DownsampleAfterDays <= 0 ? 7 : opts.DownsampleAfterDays, 1, retentionDays - 1);
        DateTime utcNow = DateTime.UtcNow;
        DateTime cutoff = utcNow - TimeSpan.FromDays(retentionDays);
        DateTime downsampleBefore = utcNow - TimeSpan.FromDays(downsampleAfterDays);
        DateTime zeroCutoff = utcNow.AddHours(-1);

        int ifaceDownsampled = await DownsampleInterfaceSamplesAsync(db, cutoff, downsampleBefore, cancellationToken);
        int serverDownsampled = await DownsampleServerSamplesAsync(db, cutoff, downsampleBefore, cancellationToken);

        int serverDeleted = await db.MikroTikServerTrafficSamples
            .Where(s => s.CapturedAtUtc < cutoff)
            .ExecuteDeleteAsync(cancellationToken);

        int ifaceExpired = await db.MikroTikInterfaceTrafficSamples
            .Where(s => s.CapturedAtUtc < cutoff)
            .ExecuteDeleteAsync(cancellationToken);

        int ifaceJunk = await db.MikroTikInterfaceTrafficSamples
            .Where(s =>
                s.InterfaceName.Contains("pppoe") ||
                s.InterfaceName.Contains("PPPoE") ||
                s.InterfaceName.Contains("<pppoe-") ||
                (s.RxBps <= 0 && s.TxBps <= 0 && s.CapturedAtUtc < zeroCutoff))
            .ExecuteDeleteAsync(cancellationToken);

        if (serverDeleted > 0 || ifaceExpired > 0 || ifaceJunk > 0 || ifaceDownsampled > 0 || serverDownsampled > 0)
        {
            _logger.LogInformation(
                "Traffic retention purge: serverDeleted={ServerDeleted}, ifaceExpired={IfaceExpired}, ifaceJunk={IfaceJunk}, ifaceDownsampled={IfaceDown}, serverDownsampled={ServerDown}, cutoff={Cutoff:o}",
                serverDeleted,
                ifaceExpired,
                ifaceJunk,
                ifaceDownsampled,
                serverDownsampled,
                cutoff);
        }
    }

    private static async Task<int> DownsampleInterfaceSamplesAsync(
        ApplicationDbContext db,
        DateTime retentionCutoff,
        DateTime downsampleBefore,
        CancellationToken ct)
    {
        var buckets = await db.MikroTikInterfaceTrafficSamples.AsNoTracking()
            .Where(s => s.CapturedAtUtc >= retentionCutoff && s.CapturedAtUtc < downsampleBefore)
            .GroupBy(s => new
            {
                s.NetworkId,
                s.MikroTikServerId,
                s.InterfaceName,
                s.CapturedAtUtc.Year,
                s.CapturedAtUtc.Month,
                s.CapturedAtUtc.Day,
                s.CapturedAtUtc.Hour,
            })
            .Select(g => new
            {
                g.Key.NetworkId,
                g.Key.MikroTikServerId,
                g.Key.InterfaceName,
                g.Key.Year,
                g.Key.Month,
                g.Key.Day,
                g.Key.Hour,
                Count = g.Count(),
                RxAvg = g.Average(x => x.RxBps),
                TxAvg = g.Average(x => x.TxBps),
            })
            .Where(g => g.Count > 1)
            .Take(2000)
            .ToListAsync(ct);

        int replaced = 0;
        foreach (var bucket in buckets)
        {
            DateTime hourStart = new(bucket.Year, bucket.Month, bucket.Day, bucket.Hour, 0, 0, DateTimeKind.Utc);
            DateTime hourEnd = hourStart.AddHours(1);

            int deleted = await db.MikroTikInterfaceTrafficSamples
                .Where(s =>
                    s.MikroTikServerId == bucket.MikroTikServerId
                    && s.InterfaceName == bucket.InterfaceName
                    && s.CapturedAtUtc >= hourStart
                    && s.CapturedAtUtc < hourEnd)
                .ExecuteDeleteAsync(ct);

            if (deleted <= 0)
            {
                continue;
            }

            db.MikroTikInterfaceTrafficSamples.Add(new MikroTikInterfaceTrafficSample
            {
                NetworkId = bucket.NetworkId,
                MikroTikServerId = bucket.MikroTikServerId,
                InterfaceName = bucket.InterfaceName.Length > 128 ? bucket.InterfaceName[..128] : bucket.InterfaceName,
                CapturedAtUtc = hourStart,
                RxBps = Math.Max(0d, bucket.RxAvg),
                TxBps = Math.Max(0d, bucket.TxAvg),
            });
            replaced += deleted;
        }

        if (replaced > 0)
        {
            await db.SaveChangesAsync(ct);
        }

        return replaced;
    }

    private static async Task<int> DownsampleServerSamplesAsync(
        ApplicationDbContext db,
        DateTime retentionCutoff,
        DateTime downsampleBefore,
        CancellationToken ct)
    {
        var buckets = await db.MikroTikServerTrafficSamples.AsNoTracking()
            .Where(s => s.CapturedAtUtc >= retentionCutoff && s.CapturedAtUtc < downsampleBefore)
            .GroupBy(s => new
            {
                s.NetworkId,
                s.MikroTikServerId,
                s.CapturedAtUtc.Year,
                s.CapturedAtUtc.Month,
                s.CapturedAtUtc.Day,
                s.CapturedAtUtc.Hour,
            })
            .Select(g => new
            {
                g.Key.NetworkId,
                g.Key.MikroTikServerId,
                g.Key.Year,
                g.Key.Month,
                g.Key.Day,
                g.Key.Hour,
                Count = g.Count(),
                RxAvg = g.Average(x => x.RxBps),
                TxAvg = g.Average(x => x.TxBps),
                IfaceAvg = g.Average(x => x.InterfaceCount),
            })
            .Where(g => g.Count > 1)
            .Take(2000)
            .ToListAsync(ct);

        int replaced = 0;
        foreach (var bucket in buckets)
        {
            DateTime hourStart = new(bucket.Year, bucket.Month, bucket.Day, bucket.Hour, 0, 0, DateTimeKind.Utc);
            DateTime hourEnd = hourStart.AddHours(1);

            int deleted = await db.MikroTikServerTrafficSamples
                .Where(s =>
                    s.MikroTikServerId == bucket.MikroTikServerId
                    && s.CapturedAtUtc >= hourStart
                    && s.CapturedAtUtc < hourEnd)
                .ExecuteDeleteAsync(ct);

            if (deleted <= 0)
            {
                continue;
            }

            db.MikroTikServerTrafficSamples.Add(new MikroTikServerTrafficSample
            {
                NetworkId = bucket.NetworkId,
                MikroTikServerId = bucket.MikroTikServerId,
                CapturedAtUtc = hourStart,
                InterfaceCount = (int)Math.Round(bucket.IfaceAvg),
                RxBps = Math.Max(0d, bucket.RxAvg),
                TxBps = Math.Max(0d, bucket.TxAvg),
            });
            replaced += deleted;
        }

        if (replaced > 0)
        {
            await db.SaveChangesAsync(ct);
        }

        return replaced;
    }
}
