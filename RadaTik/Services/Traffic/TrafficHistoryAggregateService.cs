using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Dtos.Traffic;

namespace RadaTik.Services.Traffic;

/// <summary>
/// Aggregates traffic history in SQL so report endpoints do not load full sample ranges into memory.
/// </summary>
public sealed class TrafficHistoryAggregateService
{
    private readonly ApplicationDbContext _db;

    public TrafficHistoryAggregateService(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<TrafficPeriodStatisticsDto> AggregateServerPeriodAsync(
        int serverId,
        string periodKey,
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken ct = default)
    {
        var agg = await _db.MikroTikServerTrafficSamples.AsNoTracking()
            .Where(s => s.MikroTikServerId == serverId && s.CapturedAtUtc >= fromUtc && s.CapturedAtUtc <= toUtc)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Samples = g.Count(),
                RxMin = g.Min(x => x.RxBps),
                RxAvg = g.Average(x => x.RxBps),
                RxMax = g.Max(x => x.RxBps),
                TxMin = g.Min(x => x.TxBps),
                TxAvg = g.Average(x => x.TxBps),
                TxMax = g.Max(x => x.TxBps),
            })
            .FirstOrDefaultAsync(ct);

        if (agg == null || agg.Samples == 0)
        {
            return EmptyPeriod(periodKey, fromUtc, toUtc);
        }

        return new TrafficPeriodStatisticsDto
        {
            PeriodKey = periodKey,
            FromUtcIso = fromUtc.ToString("o"),
            ToUtcIso = toUtc.ToString("o"),
            Samples = agg.Samples,
            RxMinBps = agg.RxMin,
            RxAvgBps = agg.RxAvg,
            RxMaxBps = agg.RxMax,
            TxMinBps = agg.TxMin,
            TxAvgBps = agg.TxAvg,
            TxMaxBps = agg.TxMax,
        };
    }

    public async Task<IReadOnlyList<TrafficTrendPointDto>> AggregateServerTrendAsync(
        int serverId,
        string periodKey,
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken ct = default)
    {
        TimeSpan span = toUtc - fromUtc;
        bool byMinute = periodKey is "1m" or "15m" or "30m" || span <= TimeSpan.FromHours(2);
        bool byHour = !byMinute && (periodKey is "1h" or "12h" or "day" || span <= TimeSpan.FromDays(3));

        if (byMinute)
        {
            var rows = await _db.MikroTikServerTrafficSamples.AsNoTracking()
                .Where(s => s.MikroTikServerId == serverId && s.CapturedAtUtc >= fromUtc && s.CapturedAtUtc <= toUtc)
                .GroupBy(s => new
                {
                    s.CapturedAtUtc.Year,
                    s.CapturedAtUtc.Month,
                    s.CapturedAtUtc.Day,
                    s.CapturedAtUtc.Hour,
                    s.CapturedAtUtc.Minute,
                })
                .Select(g => new
                {
                    g.Key.Year,
                    g.Key.Month,
                    g.Key.Day,
                    g.Key.Hour,
                    g.Key.Minute,
                    RxAvg = g.Average(x => x.RxBps),
                    TxAvg = g.Average(x => x.TxBps),
                })
                .OrderBy(r => r.Year).ThenBy(r => r.Month).ThenBy(r => r.Day).ThenBy(r => r.Hour).ThenBy(r => r.Minute)
                .ToListAsync(ct);

            return rows.Select(r => new TrafficTrendPointDto
            {
                BucketUtcIso = new DateTime(r.Year, r.Month, r.Day, r.Hour, r.Minute, 0, DateTimeKind.Utc).ToString("o"),
                RxAvgBps = r.RxAvg,
                TxAvgBps = r.TxAvg,
            }).ToList();
        }

        if (byHour)
        {
            var rows = await _db.MikroTikServerTrafficSamples.AsNoTracking()
                .Where(s => s.MikroTikServerId == serverId && s.CapturedAtUtc >= fromUtc && s.CapturedAtUtc <= toUtc)
                .GroupBy(s => new
                {
                    s.CapturedAtUtc.Year,
                    s.CapturedAtUtc.Month,
                    s.CapturedAtUtc.Day,
                    s.CapturedAtUtc.Hour,
                })
                .Select(g => new
                {
                    g.Key.Year,
                    g.Key.Month,
                    g.Key.Day,
                    g.Key.Hour,
                    RxAvg = g.Average(x => x.RxBps),
                    TxAvg = g.Average(x => x.TxBps),
                })
                .OrderBy(r => r.Year).ThenBy(r => r.Month).ThenBy(r => r.Day).ThenBy(r => r.Hour)
                .ToListAsync(ct);

            return rows.Select(r => new TrafficTrendPointDto
            {
                BucketUtcIso = new DateTime(r.Year, r.Month, r.Day, r.Hour, 0, 0, DateTimeKind.Utc).ToString("o"),
                RxAvgBps = r.RxAvg,
                TxAvgBps = r.TxAvg,
            }).ToList();
        }

        var dayRows = await _db.MikroTikServerTrafficSamples.AsNoTracking()
            .Where(s => s.MikroTikServerId == serverId && s.CapturedAtUtc >= fromUtc && s.CapturedAtUtc <= toUtc)
            .GroupBy(s => new
            {
                s.CapturedAtUtc.Year,
                s.CapturedAtUtc.Month,
                s.CapturedAtUtc.Day,
            })
            .Select(g => new
            {
                g.Key.Year,
                g.Key.Month,
                g.Key.Day,
                RxAvg = g.Average(x => x.RxBps),
                TxAvg = g.Average(x => x.TxBps),
            })
            .OrderBy(r => r.Year).ThenBy(r => r.Month).ThenBy(r => r.Day)
            .ToListAsync(ct);

        return dayRows.Select(r => new TrafficTrendPointDto
        {
            BucketUtcIso = new DateTime(r.Year, r.Month, r.Day, 0, 0, 0, DateTimeKind.Utc).ToString("o"),
            RxAvgBps = r.RxAvg,
            TxAvgBps = r.TxAvg,
        }).ToList();
    }

    public async Task<IReadOnlyList<TrafficInterfacePeriodStatisticsDto>> AggregateInterfacePeriodsAsync(
        int serverId,
        string serverName,
        string periodKey,
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken ct = default)
    {
        var rows = await _db.MikroTikInterfaceTrafficSamples.AsNoTracking()
            .Where(s => s.MikroTikServerId == serverId && s.CapturedAtUtc >= fromUtc && s.CapturedAtUtc <= toUtc)
            .GroupBy(s => s.InterfaceName)
            .Select(g => new
            {
                InterfaceName = g.Key,
                Samples = g.Count(),
                RxMin = g.Min(x => x.RxBps),
                RxAvg = g.Average(x => x.RxBps),
                RxMax = g.Max(x => x.RxBps),
                TxMin = g.Min(x => x.TxBps),
                TxAvg = g.Average(x => x.TxBps),
                TxMax = g.Max(x => x.TxBps),
            })
            .ToListAsync(ct);

        return rows
            .Where(r => !MikroTikTrafficSnapshotReader.IsDynamicPppoe(r.InterfaceName, type: null))
            .OrderBy(r => r.InterfaceName, StringComparer.OrdinalIgnoreCase)
            .Select(r => new TrafficInterfacePeriodStatisticsDto
            {
                ServerId = serverId,
                ServerName = serverName,
                InterfaceName = r.InterfaceName,
                PeriodKey = periodKey,
                FromUtcIso = fromUtc.ToString("o"),
                ToUtcIso = toUtc.ToString("o"),
                Samples = r.Samples,
                RxMinBps = r.RxMin,
                RxAvgBps = r.RxAvg,
                RxMaxBps = r.RxMax,
                TxMinBps = r.TxMin,
                TxAvgBps = r.TxAvg,
                TxMaxBps = r.TxMax,
            })
            .ToList();
    }

    public async Task<(TrafficPeriodStatisticsDto Aggregate, IReadOnlyList<TrafficInterfacePeriodStatisticsDto> Interfaces)>
        AggregateSelectionAsync(
            IReadOnlyCollection<int> serverIds,
            IReadOnlyDictionary<int, string> serverNames,
            HashSet<string>? selectedKeys,
            string periodKey,
            DateTime fromUtc,
            DateTime toUtc,
            CancellationToken ct = default)
    {
        var perIface = await _db.MikroTikInterfaceTrafficSamples.AsNoTracking()
            .Where(s => serverIds.Contains(s.MikroTikServerId) && s.CapturedAtUtc >= fromUtc && s.CapturedAtUtc <= toUtc)
            .GroupBy(s => new { s.MikroTikServerId, s.InterfaceName })
            .Select(g => new
            {
                g.Key.MikroTikServerId,
                g.Key.InterfaceName,
                Samples = g.Count(),
                RxMin = g.Min(x => x.RxBps),
                RxAvg = g.Average(x => x.RxBps),
                RxMax = g.Max(x => x.RxBps),
                TxMin = g.Min(x => x.TxBps),
                TxAvg = g.Average(x => x.TxBps),
                TxMax = g.Max(x => x.TxBps),
            })
            .ToListAsync(ct);

        List<TrafficInterfacePeriodStatisticsDto> interfaces = perIface
            .Where(r => !MikroTikTrafficSnapshotReader.IsDynamicPppoe(r.InterfaceName, type: null))
            .Where(r =>
                selectedKeys == null
                || selectedKeys.Contains($"{r.MikroTikServerId}::{r.InterfaceName}"))
            .OrderBy(r => serverNames.GetValueOrDefault(r.MikroTikServerId, ""), StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.InterfaceName, StringComparer.OrdinalIgnoreCase)
            .Select(r => new TrafficInterfacePeriodStatisticsDto
            {
                ServerId = r.MikroTikServerId,
                ServerName = serverNames.GetValueOrDefault(r.MikroTikServerId, $"Server #{r.MikroTikServerId}"),
                InterfaceName = r.InterfaceName,
                PeriodKey = periodKey,
                FromUtcIso = fromUtc.ToString("o"),
                ToUtcIso = toUtc.ToString("o"),
                Samples = r.Samples,
                RxMinBps = r.RxMin,
                RxAvgBps = r.RxAvg,
                RxMaxBps = r.RxMax,
                TxMinBps = r.TxMin,
                TxAvgBps = r.TxAvg,
                TxMaxBps = r.TxMax,
            })
            .ToList();

        // Minute-bucketed sums across selected interfaces (still aggregated in SQL first).
        var minuteRows = await _db.MikroTikInterfaceTrafficSamples.AsNoTracking()
            .Where(s => serverIds.Contains(s.MikroTikServerId) && s.CapturedAtUtc >= fromUtc && s.CapturedAtUtc <= toUtc)
            .GroupBy(s => new
            {
                s.MikroTikServerId,
                s.InterfaceName,
                s.CapturedAtUtc.Year,
                s.CapturedAtUtc.Month,
                s.CapturedAtUtc.Day,
                s.CapturedAtUtc.Hour,
                s.CapturedAtUtc.Minute,
            })
            .Select(g => new
            {
                g.Key.MikroTikServerId,
                g.Key.InterfaceName,
                g.Key.Year,
                g.Key.Month,
                g.Key.Day,
                g.Key.Hour,
                g.Key.Minute,
                Rx = g.Average(x => x.RxBps),
                Tx = g.Average(x => x.TxBps),
            })
            .ToListAsync(ct);

        List<(double Rx, double Tx)> aggregatePoints = minuteRows
            .Where(r => !MikroTikTrafficSnapshotReader.IsDynamicPppoe(r.InterfaceName, type: null))
            .Where(r =>
                selectedKeys == null
                || selectedKeys.Contains($"{r.MikroTikServerId}::{r.InterfaceName}"))
            .GroupBy(r => (r.Year, r.Month, r.Day, r.Hour, r.Minute))
            .Select(g => (
                Rx: g.Sum(x => Math.Max(0d, x.Rx)),
                Tx: g.Sum(x => Math.Max(0d, x.Tx))))
            .ToList();

        TrafficPeriodStatisticsDto aggregate = aggregatePoints.Count == 0
            ? EmptyPeriod(periodKey, fromUtc, toUtc)
            : new TrafficPeriodStatisticsDto
            {
                PeriodKey = periodKey,
                FromUtcIso = fromUtc.ToString("o"),
                ToUtcIso = toUtc.ToString("o"),
                Samples = aggregatePoints.Count,
                RxMinBps = aggregatePoints.Min(p => p.Rx),
                RxAvgBps = aggregatePoints.Average(p => p.Rx),
                RxMaxBps = aggregatePoints.Max(p => p.Rx),
                TxMinBps = aggregatePoints.Min(p => p.Tx),
                TxAvgBps = aggregatePoints.Average(p => p.Tx),
                TxMaxBps = aggregatePoints.Max(p => p.Tx),
            };

        return (aggregate, interfaces);
    }

    private static TrafficPeriodStatisticsDto EmptyPeriod(string periodKey, DateTime fromUtc, DateTime toUtc) =>
        new()
        {
            PeriodKey = periodKey,
            FromUtcIso = fromUtc.ToString("o"),
            ToUtcIso = toUtc.ToString("o"),
            Samples = 0,
        };
}
