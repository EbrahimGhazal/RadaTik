using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Services.Traffic;

namespace RadaTik.Services.CustomerService;

public sealed class CustomerServiceAiTechnicalReportService(
    ApplicationDbContext db,
    TrafficHistoryAggregateService trafficAgg) : ICustomerServiceAiTechnicalReportService
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    public async Task<CustomerServiceAiTechnicalReport> CreateFromLiveTrafficAsync(
        CreateTechnicalReportCommand command,
        CancellationToken ct = default)
    {
        int companyId = await ResolveCompanyNetworkIdAsync(command.NetworkId, ct);
        (DateTime fromUtc, DateTime toUtc, string periodKey) = ResolveWindow(command.Period);
        List<int> scope = await PricingChargeHelper.GetCompanyScopeNetworkIdsAsync(db, companyId);

        var servers = await db.MikroTikServers.AsNoTracking()
            .Where(s => s.IsActive && s.NetworkId.HasValue && scope.Contains(s.NetworkId.Value))
            .OrderBy(s => s.Name)
            .Select(s => new { s.Id, s.Name })
            .Take(40)
            .ToListAsync(ct);

        var statsRows = new List<object>();
        var chartSeries = new List<object>();
        string[]? sharedLabels = null;
        int totalSamples = 0;
        var summaryParts = new List<string>();

        foreach (var server in servers)
        {
            var period = await trafficAgg.AggregateServerPeriodAsync(
                server.Id, periodKey, fromUtc, toUtc, ct);
            IReadOnlyList<Dtos.Traffic.TrafficTrendPointDto> trend =
                await trafficAgg.AggregateServerTrendAsync(server.Id, periodKey, fromUtc, toUtc, ct);

            totalSamples += period.Samples;
            double rxAvg = period.RxAvgBps ?? 0;
            double rxMax = period.RxMaxBps ?? 0;
            double rxMin = period.RxMinBps ?? 0;
            double txAvg = period.TxAvgBps ?? 0;
            double txMin = period.TxMinBps ?? 0;
            double txMax = period.TxMaxBps ?? 0;
            double suggestedThreshold = SuggestThresholdBps(rxAvg, rxMax);

            statsRows.Add(new
            {
                serverId = server.Id,
                serverName = server.Name,
                samples = period.Samples,
                rxMinBps = rxMin,
                rxAvgBps = rxAvg,
                rxMaxBps = rxMax,
                txMinBps = txMin,
                txAvgBps = txAvg,
                txMaxBps = txMax,
                suggestedThresholdBps = suggestedThreshold,
                suggestedThresholdLabel = FormatBps(suggestedThreshold)
            });

            if (period.Samples > 0)
            {
                summaryParts.Add(
                    $"{server.Name}: سحب متوسط {FormatBps(rxAvg)}، ذروة {FormatBps(rxMax)}، عتبة مقترحة {FormatBps(suggestedThreshold)}");
            }

            if (trend.Count == 0)
            {
                continue;
            }

            sharedLabels ??= trend.Select(FormatBucketLabel).ToArray();
            chartSeries.Add(new
            {
                label = $"{server.Name} RX",
                data = trend.Select(t => Math.Round(t.RxAvgBps / 1_000_000d, 3)).ToArray(),
                borderWidth = 2,
                tension = 0.25,
                fill = false
            });
            chartSeries.Add(new
            {
                label = $"{server.Name} TX",
                data = trend.Select(t => Math.Round(t.TxAvgBps / 1_000_000d, 3)).ToArray(),
                borderWidth = 1,
                borderDash = new[] { 4, 3 },
                tension = 0.25,
                fill = false
            });
        }

        // مخطط مجمّع للشركة إن وُجدت عيّنات عبر أكثر من سيرفر
        if (servers.Count > 1 && totalSamples > 0)
        {
            IReadOnlyList<object> companyBuckets = await AggregateCompanyBucketsAsync(
                servers.Select(s => s.Id).ToList(), periodKey, fromUtc, toUtc, ct);
            if (companyBuckets.Count > 0)
            {
                // يُعرض كسلسلة أولى عبر إعادة ترتيب الواجهة؛ نخزّنه كـ companyTrend في stats
                statsRows.Insert(0, new
                {
                    serverId = 0,
                    serverName = "إجمالي الشركة (متوسط)",
                    samples = totalSamples,
                    note = "متوسط RX/TX عبر السيرفرات النشطة في النطاق"
                });
            }
        }

        string periodLabel = command.Period switch
        {
            AiTechnicalReportPeriod.Weekly => "أسبوعي",
            AiTechnicalReportPeriod.Monthly => "شهري",
            AiTechnicalReportPeriod.AdHoc => "حسب الطلب",
            _ => "يومي"
        };

        string title = string.IsNullOrWhiteSpace(command.TitleOverride)
            ? $"تقرير ترافك {periodLabel} — {DateTime.Now:yyyy/MM/dd HH:mm}"
            : Truncate(command.TitleOverride.Trim(), 200);

        string summary = string.IsNullOrWhiteSpace(command.SummaryOverride)
            ? BuildDefaultSummary(periodLabel, servers.Count, totalSamples, summaryParts)
            : Truncate(command.SummaryOverride.Trim(), 8000);

        var chartPayload = new
        {
            type = "line",
            unit = "Mbps",
            labels = sharedLabels ?? Array.Empty<string>(),
            datasets = chartSeries
        };

        var row = new CustomerServiceAiTechnicalReport
        {
            NetworkId = companyId,
            CreatedByAiAgentId = command.AiAgentId,
            ConversationId = command.ConversationId,
            Period = command.Period,
            Status = AiTechnicalReportStatus.Published,
            Title = title,
            SummaryArabic = summary,
            ChartJson = JsonSerializer.Serialize(chartPayload, JsonOpts),
            StatsJson = JsonSerializer.Serialize(statsRows, JsonOpts),
            PeriodFromUtc = fromUtc,
            PeriodToUtc = toUtc,
            SampleCount = totalSamples,
            CreatedAtUtc = DateTime.UtcNow
        };

        db.CustomerServiceAiTechnicalReports.Add(row);
        await db.SaveChangesAsync(ct);
        return row;
    }

    public async Task<IReadOnlyList<CustomerServiceAiTechnicalReport>> ListAsync(
        int selectedOrCompanyNetworkId,
        int take = 40,
        CancellationToken ct = default)
    {
        int companyId = await ResolveCompanyNetworkIdAsync(selectedOrCompanyNetworkId, ct);
        return await db.CustomerServiceAiTechnicalReports.AsNoTracking()
            .Where(r => r.NetworkId == companyId)
            .OrderByDescending(r => r.CreatedAtUtc)
            .Take(Math.Clamp(take, 1, 100))
            .ToListAsync(ct);
    }

    public async Task<CustomerServiceAiTechnicalReport?> GetAsync(
        int selectedOrCompanyNetworkId,
        int reportId,
        CancellationToken ct = default)
    {
        int companyId = await ResolveCompanyNetworkIdAsync(selectedOrCompanyNetworkId, ct);
        return await db.CustomerServiceAiTechnicalReports.AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == reportId && r.NetworkId == companyId, ct);
    }

    private async Task<IReadOnlyList<object>> AggregateCompanyBucketsAsync(
        List<int> serverIds,
        string periodKey,
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken ct)
    {
        // Reserved for future company-wide series; per-server series already cover the chart.
        _ = serverIds;
        _ = periodKey;
        _ = fromUtc;
        _ = toUtc;
        _ = ct;
        return Array.Empty<object>();
    }

    private static (DateTime fromUtc, DateTime toUtc, string periodKey) ResolveWindow(AiTechnicalReportPeriod period)
    {
        DateTime toUtc = DateTime.UtcNow;
        return period switch
        {
            AiTechnicalReportPeriod.Weekly => (toUtc.AddDays(-7), toUtc, "week"),
            AiTechnicalReportPeriod.Monthly => (toUtc.AddDays(-30), toUtc, "month"),
            AiTechnicalReportPeriod.AdHoc => (toUtc.AddHours(-12), toUtc, "12h"),
            _ => (toUtc.AddHours(-24), toUtc, "day")
        };
    }

    private static double SuggestThresholdBps(double rxAvg, double rxMax)
    {
        if (rxAvg <= 0 && rxMax <= 0)
        {
            return 0;
        }

        // هامش أمان فوق المتوسط مع سقف تحت الذروة قليلاً
        double fromAvg = rxAvg * 1.25;
        double fromMax = rxMax > 0 ? rxMax * 0.85 : fromAvg;
        double suggested = Math.Max(fromAvg, fromMax * 0.5);
        if (rxMax > 0)
        {
            suggested = Math.Min(suggested, rxMax * 0.95);
        }

        return Math.Round(suggested, 0);
    }

    private static string BuildDefaultSummary(
        string periodLabel,
        int serverCount,
        int sampleCount,
        List<string> parts)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"تقرير ترافك {periodLabel} مبني على عيّنات حية من MikroTik.");
        sb.AppendLine($"عدد السيرفرات/الأبراج في النطاق: {serverCount} — إجمالي العيّنات: {sampleCount:N0}.");
        if (sampleCount == 0)
        {
            sb.AppendLine("لا توجد عيّنات ترافك محفوظة لهذه الفترة بعد. تأكد من تشغيل تجميع الترافك ثم أعد إنشاء التقرير.");
        }
        else
        {
            sb.AppendLine("ملخص سريع:");
            foreach (string line in parts.Take(12))
            {
                sb.AppendLine("• " + line);
            }

            sb.AppendLine();
            sb.AppendLine("العتبات المقترحة للمراجعة البشرية فقط — لا تُطبَّق تلقائياً على MikroTik.");
        }

        return Truncate(sb.ToString().Trim(), 8000);
    }

    private static string FormatBucketLabel(Dtos.Traffic.TrafficTrendPointDto point)
    {
        if (!DateTime.TryParse(point.BucketUtcIso, CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out DateTime utc))
        {
            return point.BucketUtcIso;
        }

        DateTime local = utc.ToLocalTime();
        return local.Minute == 0 && local.Hour == 0 && local.Second == 0
            ? local.ToString("MM/dd", CultureInfo.InvariantCulture)
            : local.ToString("HH:mm", CultureInfo.InvariantCulture);
    }

    private static string FormatBps(double bps)
    {
        if (bps <= 0)
        {
            return "0";
        }

        if (bps >= 1_000_000_000)
        {
            return $"{bps / 1_000_000_000d:0.##} Gbps";
        }

        if (bps >= 1_000_000)
        {
            return $"{bps / 1_000_000d:0.##} Mbps";
        }

        if (bps >= 1_000)
        {
            return $"{bps / 1_000d:0.##} Kbps";
        }

        return $"{bps:0} bps";
    }

    private async Task<int> ResolveCompanyNetworkIdAsync(int selectedNetworkId, CancellationToken ct)
    {
        var selected = await db.Networks.AsNoTracking()
            .Where(n => n.Id == selectedNetworkId)
            .Select(n => new { n.Id, n.ParentNetworkId })
            .FirstOrDefaultAsync(ct);
        if (selected == null)
        {
            return selectedNetworkId;
        }

        return selected.ParentNetworkId ?? selected.Id;
    }

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max];
}
