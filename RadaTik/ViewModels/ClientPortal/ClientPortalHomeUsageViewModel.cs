using System.Text.Json.Serialization;
using RadaTik.Services.Traffic;

namespace RadaTik.ViewModels.ClientPortal;

public sealed class ClientPortalHomeUsageDayRow
{
    public int DayOfMonth { get; init; }
    public string Formatted { get; init; } = "0 بايت";
    public bool IsToday { get; init; }
    public bool HasUsage { get; init; }
}

public sealed class ClientPortalHomeUsageViewModel
{
    public string MonthKey { get; init; } = "";
    public string MonthLabelAr { get; init; } = "";
    public string TodayFormatted { get; init; } = "—";
    public string MonthFormatted { get; init; } = "—";
    public string AverageFormatted { get; init; } = "—";
    public string ChartUnit { get; init; } = "م.ب";
    public string? ChartNoteAr { get; init; }
    public IReadOnlyList<int> DayLabels { get; init; } = Array.Empty<int>();
    public IReadOnlyList<double> DayValues { get; init; } = Array.Empty<double>();
    public IReadOnlyList<string> DayFormatted { get; init; } = Array.Empty<string>();
    public IReadOnlyList<ClientPortalHomeUsageDayRow> DayRows { get; init; } =
        Array.Empty<ClientPortalHomeUsageDayRow>();

    public static ClientPortalHomeUsageViewModel FromDaily(ClientCurrentMonthDailyUsage daily)
    {
        long peak = daily.Days.Count == 0 ? 0 : daily.Days.Max(d => d.DownloadBytes);
        if (peak <= 0)
        {
            peak = daily.MeasuredMonthBytes;
        }

        bool useGb = peak >= 800L * 1024L * 1024L;
        double divisor = useGb ? (1024d * 1024d * 1024d) : (1024d * 1024d);
        string unit = useGb ? "ج.ب" : "م.ب";

        ClientDailyDownloadPoint[] elapsed = daily.Days
            .Where(d => d.DayOfMonth <= daily.DaysElapsed)
            .ToArray();

        return new ClientPortalHomeUsageViewModel
        {
            MonthKey = daily.MonthKey,
            MonthLabelAr = daily.MonthLabelAr,
            TodayFormatted = ClientMonthlyDownloadPolicy.FormatBytes(daily.TodayBytes),
            MonthFormatted = ClientMonthlyDownloadPolicy.FormatBytes(daily.MonthBytes),
            AverageFormatted = ClientMonthlyDownloadPolicy.FormatBytes(daily.AverageBytesPerDay),
            ChartUnit = unit,
            ChartNoteAr = daily.ChartNoteAr,
            DayLabels = daily.Days.Select(d => d.DayOfMonth).ToArray(),
            DayValues = daily.Days
                .Select(d => Math.Round(d.DownloadBytes / divisor, useGb ? 2 : 1))
                .ToArray(),
            DayFormatted = daily.Days
                .Select(d => ClientMonthlyDownloadPolicy.FormatBytes(d.DownloadBytes))
                .ToArray(),
            DayRows = elapsed
                .OrderByDescending(d => d.DayOfMonth)
                .Select(d => new ClientPortalHomeUsageDayRow
                {
                    DayOfMonth = d.DayOfMonth,
                    Formatted = ClientMonthlyDownloadPolicy.FormatBytes(d.DownloadBytes),
                    IsToday = d.IsToday,
                    HasUsage = d.DownloadBytes > 0,
                })
                .ToArray(),
        };
    }
}

public sealed class ClientPortalHomeUsageChartDto
{
    [JsonPropertyName("labels")]
    public IReadOnlyList<int> Labels { get; init; } = Array.Empty<int>();

    [JsonPropertyName("values")]
    public IReadOnlyList<double> Values { get; init; } = Array.Empty<double>();

    [JsonPropertyName("formatted")]
    public IReadOnlyList<string> Formatted { get; init; } = Array.Empty<string>();

    [JsonPropertyName("unit")]
    public string Unit { get; init; } = "م.ب";

    [JsonPropertyName("monthLabel")]
    public string MonthLabel { get; init; } = "";
}
