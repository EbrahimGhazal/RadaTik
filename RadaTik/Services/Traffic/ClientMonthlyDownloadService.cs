using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;

namespace RadaTik.Services.Traffic;

public sealed class ClientMonthlyDownloadSnapshot
{
    public string MonthKey { get; init; } = "";
    public long DownloadBytes { get; init; }
    public string NextResetUtcIso { get; init; } = "";
}

public sealed class ClientDailyDownloadPoint
{
    public string DayKey { get; init; } = "";
    public int DayOfMonth { get; init; }
    public long DownloadBytes { get; init; }
    public bool IsToday { get; init; }
}

public sealed class ClientCurrentMonthDailyUsage
{
    public string MonthKey { get; init; } = "";
    public string MonthLabelAr { get; init; } = "";
    public long MonthBytes { get; init; }
    public long TodayBytes { get; init; }
    public long AverageBytesPerDay { get; init; }
    public int DaysElapsed { get; init; }
    public int DaysInMonth { get; init; }
    public long MeasuredMonthBytes { get; init; }
    public string? ChartNoteAr { get; init; }
    public IReadOnlyList<ClientDailyDownloadPoint> Days { get; init; } =
        Array.Empty<ClientDailyDownloadPoint>();
}

public sealed class ClientMonthlyDownloadHistoryRow
{
    public string MonthKey { get; init; } = "";
    public string MonthLabelAr { get; init; } = "";
    public long DownloadBytes { get; init; }
    public string DownloadFormatted { get; init; } = "";
    public double DownloadGigabytes { get; init; }
    public bool IsCurrentMonth { get; init; }
    public string StatusLabelAr { get; init; } = "";
    public int DaysInMonth { get; init; }
    public int MeasuredDays { get; init; }
    public long AverageBytesPerDay { get; init; }
    public string AverageFormatted { get; init; } = "";
    public double? ChangePercentVsPrevious { get; init; }
    public DateTime? LastUpdatedUtc { get; init; }
    public string? LastUpdatedDamascusText { get; init; }
    public string CurrentSpeedDisplay { get; set; } = "—";
    public string NeededSpeedDisplay { get; set; } = "—";
    public bool NeedsUpgrade { get; set; }
}

public sealed class ClientMonthlyDownloadHistory
{
    public string CurrentMonthKey { get; init; } = "";
    public long CurrentMonthBytes { get; init; }
    public long LifetimeBytes { get; init; }
    public long PeakMonthBytes { get; init; }
    public string? PeakMonthKey { get; init; }
    public string NextResetUtcIso { get; init; } = "";
    public string CurrentSpeedDisplay { get; set; } = "—";
    public decimal CurrentSpeedMbps { get; set; }
    public string NeededSpeedDisplay { get; set; } = "—";
    public decimal NeededSpeedMbps { get; set; }
    public bool NeedsUpgrade { get; set; }
    public string NeededSpeedNote { get; set; } = "";
    public IReadOnlyList<ClientMonthlyDownloadHistoryRow> Months { get; init; } =
        Array.Empty<ClientMonthlyDownloadHistoryRow>();
}

public sealed class ClientMonthlyDownloadService
{
    private readonly ApplicationDbContext _db;

    public ClientMonthlyDownloadService(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<ClientMonthlyDownloadSnapshot> GetCurrentAsync(
        int clientId,
        CancellationToken cancellationToken = default)
    {
        DateTime utcNow = DateTime.UtcNow;
        string monthKey = ClientMonthlyDownloadPolicy.GetMonthKey(utcNow);
        var row = await _db.ClientMonthlyDownloadUsages.AsNoTracking()
            .Where(x => x.ClientId == clientId && x.MonthKey == monthKey)
            .Select(x => new { x.DownloadBytes })
            .FirstOrDefaultAsync(cancellationToken);

        return new ClientMonthlyDownloadSnapshot
        {
            MonthKey = monthKey,
            DownloadBytes = row?.DownloadBytes ?? 0L,
            NextResetUtcIso = ClientMonthlyDownloadPolicy.GetNextMonthResetUtc(utcNow).ToString("o"),
        };
    }

    public async Task<ClientMonthlyDownloadHistory> GetHistoryAsync(
        int clientId,
        int maxMonths = 24,
        CancellationToken cancellationToken = default)
    {
        DateTime utcNow = DateTime.UtcNow;
        string currentKey = ClientMonthlyDownloadPolicy.GetMonthKey(utcNow);
        DateTime localNow = TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.SpecifyKind(utcNow, DateTimeKind.Utc),
            RadaTik.Helpers.AppClock.Zone);

        var stored = await _db.ClientMonthlyDownloadUsages.AsNoTracking()
            .Where(x => x.ClientId == clientId)
            .OrderByDescending(x => x.MonthKey)
            .Take(Math.Clamp(maxMonths, 1, 60))
            .Select(x => new MonthUsageDraft(
                x.MonthKey,
                x.DownloadBytes,
                x.UpdatedAtUtc,
                x.LastObservedAtUtc))
            .ToListAsync(cancellationToken);

        var rows = stored.ToList();
        if (!rows.Any(x => x.MonthKey == currentKey))
        {
            rows.Insert(0, new MonthUsageDraft(currentKey, 0L, utcNow, null));
        }

        rows = rows
            .OrderByDescending(x => x.MonthKey)
            .Take(Math.Clamp(maxMonths, 1, 60))
            .ToList();

        var historyRows = new List<ClientMonthlyDownloadHistoryRow>(rows.Count);
        for (int i = 0; i < rows.Count; i++)
        {
            MonthUsageDraft row = rows[i];
            MonthUsageDraft? older = i + 1 < rows.Count ? rows[i + 1] : null;
            bool isCurrent = string.Equals(row.MonthKey, currentKey, StringComparison.Ordinal);
            int daysInMonth = 30;
            int measuredDays = 30;
            if (ClientMonthlyDownloadPolicy.TryParseMonthKey(row.MonthKey, out int year, out int month))
            {
                daysInMonth = DateTime.DaysInMonth(year, month);
                measuredDays = isCurrent
                    ? Math.Clamp(localNow.Day, 1, daysInMonth)
                    : daysInMonth;
            }

            long avg = measuredDays > 0 ? row.DownloadBytes / measuredDays : 0L;
            double? changePct = null;
            if (older != null && older.DownloadBytes > 0)
            {
                changePct = ((row.DownloadBytes - (double)older.DownloadBytes) / older.DownloadBytes) * 100d;
            }

            DateTime? lastUtc = row.LastObservedAtUtc ?? (row.DownloadBytes > 0 ? row.UpdatedAtUtc : null);
            historyRows.Add(new ClientMonthlyDownloadHistoryRow
            {
                MonthKey = row.MonthKey,
                MonthLabelAr = ClientMonthlyDownloadPolicy.FormatMonthLabelAr(row.MonthKey),
                DownloadBytes = row.DownloadBytes,
                DownloadFormatted = ClientMonthlyDownloadPolicy.FormatBytes(row.DownloadBytes),
                DownloadGigabytes = Math.Round(ClientMonthlyDownloadPolicy.ToGigabytes(row.DownloadBytes), 2),
                IsCurrentMonth = isCurrent,
                StatusLabelAr = isCurrent ? "جاري" : "مكتمل",
                DaysInMonth = daysInMonth,
                MeasuredDays = measuredDays,
                AverageBytesPerDay = avg,
                AverageFormatted = ClientMonthlyDownloadPolicy.FormatBytes(avg),
                ChangePercentVsPrevious = changePct.HasValue ? Math.Round(changePct.Value, 1) : null,
                LastUpdatedUtc = lastUtc,
                LastUpdatedDamascusText = lastUtc.HasValue
                    ? RadaTik.Helpers.AppClock.Format(lastUtc.Value, "yyyy/MM/dd HH:mm")
                    : null,
            });
        }

        var peak = historyRows.OrderByDescending(x => x.DownloadBytes).FirstOrDefault();
        return new ClientMonthlyDownloadHistory
        {
            CurrentMonthKey = currentKey,
            CurrentMonthBytes = historyRows.FirstOrDefault(x => x.IsCurrentMonth)?.DownloadBytes ?? 0L,
            LifetimeBytes = historyRows.Sum(x => x.DownloadBytes),
            PeakMonthBytes = peak?.DownloadBytes ?? 0L,
            PeakMonthKey = peak?.MonthKey,
            NextResetUtcIso = ClientMonthlyDownloadPolicy.GetNextMonthResetUtc(utcNow).ToString("o"),
            Months = historyRows,
        };
    }

    public static void ApplySpeedAdvice(
        ClientMonthlyDownloadHistory history,
        decimal currentSpeedMbps,
        string? currentSpeedDisplay,
        IReadOnlyList<(decimal Mbps, string Display)> availableProfiles)
    {
        string currentLabel = string.IsNullOrWhiteSpace(currentSpeedDisplay)
            ? ClientMonthlyDownloadPolicy.FormatMbps(currentSpeedMbps)
            : currentSpeedDisplay.Trim();
        history.CurrentSpeedDisplay = currentSpeedMbps > 0 ? currentLabel : "غير محددة";
        history.CurrentSpeedMbps = currentSpeedMbps;

        foreach (ClientMonthlyDownloadHistoryRow month in history.Months)
        {
            decimal estimated = ClientMonthlyDownloadPolicy.EstimateNeededMbps(
                month.DownloadBytes,
                month.MeasuredDays);
            decimal needed = currentSpeedMbps > 0 && estimated <= currentSpeedMbps
                ? currentSpeedMbps
                : estimated;
            bool upgrade = currentSpeedMbps > 0 && estimated > currentSpeedMbps;
            month.CurrentSpeedDisplay = history.CurrentSpeedDisplay;
            month.NeededSpeedDisplay = FormatNeeded(needed, availableProfiles, upgrade);
            month.NeedsUpgrade = upgrade;
        }

        ClientMonthlyDownloadHistoryRow? currentMonth =
            history.Months.FirstOrDefault(x => x.IsCurrentMonth) ?? history.Months.FirstOrDefault();
        if (currentMonth == null)
        {
            history.NeededSpeedDisplay = history.CurrentSpeedDisplay;
            history.NeededSpeedNote = "لا توجد بيانات كافية لتقدير السرعة المطلوبة.";
            return;
        }

        decimal currentEstimated = ClientMonthlyDownloadPolicy.EstimateNeededMbps(
            currentMonth.DownloadBytes,
            currentMonth.MeasuredDays);
        decimal currentNeeded = currentSpeedMbps > 0 && currentEstimated <= currentSpeedMbps
            ? currentSpeedMbps
            : currentEstimated;
        bool currentUpgrade = currentSpeedMbps > 0 && currentEstimated > currentSpeedMbps;
        history.NeededSpeedMbps = currentNeeded;
        history.NeededSpeedDisplay = FormatNeeded(currentNeeded, availableProfiles, currentUpgrade);
        history.NeedsUpgrade = currentUpgrade;
        history.NeededSpeedNote = currentUpgrade
            ? "استهلاكك الحالي أعلى من باقتك — يُفضَّل الترقية."
            : "باقتك الحالية كافية حسب الاستهلاك المسجّل.";
    }

    private static string FormatNeeded(
        decimal neededMbps,
        IReadOnlyList<(decimal Mbps, string Display)> availableProfiles,
        bool upgrade)
    {
        string fallback = ClientMonthlyDownloadPolicy.FormatMbps(neededMbps);
        (decimal Mbps, string Display)? match = availableProfiles
            .Where(p => p.Mbps >= neededMbps)
            .OrderBy(p => p.Mbps)
            .Select(p => ((decimal Mbps, string Display)?)p)
            .FirstOrDefault();

        if (match is { } hit && !string.IsNullOrWhiteSpace(hit.Display))
        {
            return upgrade ? $"{hit.Display}" : fallback;
        }

        return fallback;
    }

    private sealed record MonthUsageDraft(
        string MonthKey,
        long DownloadBytes,
        DateTime UpdatedAtUtc,
        DateTime? LastObservedAtUtc);

    public async Task<ClientCurrentMonthDailyUsage> GetCurrentMonthDailyAsync(
        int clientId,
        CancellationToken cancellationToken = default)
    {
        DateTime utcNow = DateTime.UtcNow;
        DateTime localDate = ClientMonthlyDownloadPolicy.GetDamascusLocalDate(utcNow);
        string monthKey = $"{localDate.Year:D4}-{localDate.Month:D2}";
        string todayKey = ClientMonthlyDownloadPolicy.GetDayKey(utcNow);
        int daysInMonth = DateTime.DaysInMonth(localDate.Year, localDate.Month);
        int daysElapsed = Math.Clamp(localDate.Day, 1, daysInMonth);
        string dayPrefix = monthKey + "-";

        var stored = await _db.ClientDailyDownloadUsages.AsNoTracking()
            .Where(x => x.ClientId == clientId && x.DayKey.StartsWith(dayPrefix))
            .Select(x => new { x.DayKey, x.DownloadBytes })
            .ToListAsync(cancellationToken);

        long monthlyTotal = await _db.ClientMonthlyDownloadUsages.AsNoTracking()
            .Where(x => x.ClientId == clientId && x.MonthKey == monthKey)
            .Select(x => x.DownloadBytes)
            .FirstOrDefaultAsync(cancellationToken);

        Dictionary<string, long> byDay = stored.ToDictionary(x => x.DayKey, x => x.DownloadBytes);
        var points = new List<ClientDailyDownloadPoint>(daysInMonth);
        long measuredMonthBytes = 0;
        for (int day = 1; day <= daysInMonth; day++)
        {
            string dayKey = $"{monthKey}-{day:D2}";
            long bytes = byDay.TryGetValue(dayKey, out long value) ? value : 0L;
            if (day <= daysElapsed)
            {
                measuredMonthBytes = checked(measuredMonthBytes + bytes);
            }

            points.Add(new ClientDailyDownloadPoint
            {
                DayKey = dayKey,
                DayOfMonth = day,
                DownloadBytes = bytes,
                IsToday = string.Equals(dayKey, todayKey, StringComparison.Ordinal),
            });
        }

        // بطاقة «هذا الشهر» تفضّل العدّاد الشهري؛ المخطط يعرض الأيام الحقيقية فقط.
        long monthBytes = monthlyTotal > 0 ? monthlyTotal : measuredMonthBytes;
        long todayBytes = byDay.TryGetValue(todayKey, out long today) ? today : 0L;
        long avg = daysElapsed > 0 ? measuredMonthBytes / daysElapsed : 0L;
        string? note = null;
        if (monthlyTotal > 0 && measuredMonthBytes == 0)
        {
            note = "يُحتسب الاستهلاك تلقائياً في الخلفية. الأيام قبل بدء القياس تظهر صفراً حتى تتراكم العيّنات.";
        }
        else if (monthlyTotal > measuredMonthBytes && measuredMonthBytes > 0)
        {
            note = "القيم يومية حقيقية من الشبكة. إجمالي الشهر قد يشمل فترة قبل بدء التسجيل اليومي.";
        }

        return new ClientCurrentMonthDailyUsage
        {
            MonthKey = monthKey,
            MonthLabelAr = ClientMonthlyDownloadPolicy.FormatMonthLabelAr(monthKey),
            MonthBytes = monthBytes,
            TodayBytes = todayBytes,
            AverageBytesPerDay = avg,
            DaysElapsed = daysElapsed,
            DaysInMonth = daysInMonth,
            MeasuredMonthBytes = measuredMonthBytes,
            ChartNoteAr = note,
            Days = points,
        };
    }

    /// <summary>
    /// يحدّث عدّاد التحميل الشهري واليومي من عيّنة RX الحالية (فرق العدادات عبر الجلسات).
    /// </summary>
    public async Task<ClientMonthlyDownloadSnapshot> ApplyRxSampleAsync(
        int clientId,
        long currentRxBytes,
        CancellationToken cancellationToken = default)
    {
        await ApplyRxSamplesAsync([(clientId, currentRxBytes)], cancellationToken);

        DateTime utcNow = DateTime.UtcNow;
        string monthKey = ClientMonthlyDownloadPolicy.GetMonthKey(utcNow);
        long bytes = await _db.ClientMonthlyDownloadUsages.AsNoTracking()
            .Where(x => x.ClientId == clientId && x.MonthKey == monthKey)
            .Select(x => x.DownloadBytes)
            .FirstOrDefaultAsync(cancellationToken);

        return new ClientMonthlyDownloadSnapshot
        {
            MonthKey = monthKey,
            DownloadBytes = bytes,
            NextResetUtcIso = ClientMonthlyDownloadPolicy.GetNextMonthResetUtc(utcNow).ToString("o"),
        };
    }

    /// <summary>
    /// يطبّق عيّنات RX لعدة مشتركين دفعة واحدة (مسار الخلفية).
    /// </summary>
    public async Task ApplyRxSamplesAsync(
        IReadOnlyList<(int ClientId, long CurrentRxBytes)> samples,
        CancellationToken cancellationToken = default)
    {
        if (samples.Count == 0)
        {
            return;
        }

        DateTime utcNow = DateTime.UtcNow;
        string monthKey = ClientMonthlyDownloadPolicy.GetMonthKey(utcNow);
        string dayKey = ClientMonthlyDownloadPolicy.GetDayKey(utcNow);

        Dictionary<int, long> latestByClient = [];
        foreach ((int clientId, long currentRxBytes) in samples)
        {
            if (clientId <= 0)
            {
                continue;
            }

            latestByClient[clientId] = currentRxBytes < 0 ? 0 : currentRxBytes;
        }

        if (latestByClient.Count == 0)
        {
            return;
        }

        List<int> clientIds = latestByClient.Keys.ToList();
        Dictionary<int, ClientMonthlyDownloadUsage> monthlyByClient =
            await _db.ClientMonthlyDownloadUsages
                .Where(x => x.MonthKey == monthKey && clientIds.Contains(x.ClientId))
                .ToDictionaryAsync(x => x.ClientId, cancellationToken);
        Dictionary<int, ClientDailyDownloadUsage> dailyByClient =
            await _db.ClientDailyDownloadUsages
                .Where(x => x.DayKey == dayKey && clientIds.Contains(x.ClientId))
                .ToDictionaryAsync(x => x.ClientId, cancellationToken);

        const long maxDeltaPerSample = 50L * 1024 * 1024 * 1024;
        foreach ((int clientId, long observed) in latestByClient)
        {
            if (!monthlyByClient.TryGetValue(clientId, out ClientMonthlyDownloadUsage? row))
            {
                row = new ClientMonthlyDownloadUsage
                {
                    ClientId = clientId,
                    MonthKey = monthKey,
                    DownloadBytes = 0,
                    LastObservedRxBytes = observed,
                    LastObservedAtUtc = utcNow,
                    CreatedAtUtc = utcNow,
                    UpdatedAtUtc = utcNow,
                };
                _db.ClientMonthlyDownloadUsages.Add(row);
                monthlyByClient[clientId] = row;
                EnsureDailyRow(dailyByClient, clientId, dayKey, 0, observed, utcNow);
                continue;
            }

            long delta = ClientMonthlyDownloadPolicy.ComputeDeltaBytes(row.LastObservedRxBytes, observed);
            if (delta > maxDeltaPerSample)
            {
                delta = 0;
            }

            bool lastSampleWasToday = row.LastObservedAtUtc.HasValue
                && string.Equals(
                    ClientMonthlyDownloadPolicy.GetDayKey(row.LastObservedAtUtc.Value),
                    dayKey,
                    StringComparison.Ordinal);

            if (delta > 0)
            {
                row.DownloadBytes = checked(row.DownloadBytes + delta);
                // فرق أيام سابقة يُضاف للشهر فقط؛ اليوم يبدأ من هذه العيّنة حتى لا يُحمَّل يوم واحد باستهلاك أيام لم يُفتح فيها الحساب.
                EnsureDailyRow(
                    dailyByClient,
                    clientId,
                    dayKey,
                    lastSampleWasToday ? delta : 0,
                    observed,
                    utcNow);
            }
            else
            {
                EnsureDailyRow(dailyByClient, clientId, dayKey, 0, observed, utcNow);
            }

            row.LastObservedRxBytes = observed;
            row.LastObservedAtUtc = utcNow;
            row.UpdatedAtUtc = utcNow;
        }

        await _db.SaveChangesAsync(cancellationToken);
    }

    private void EnsureDailyRow(
        Dictionary<int, ClientDailyDownloadUsage> dailyByClient,
        int clientId,
        string dayKey,
        long addBytes,
        long observedRxBytes,
        DateTime utcNow)
    {
        if (!dailyByClient.TryGetValue(clientId, out ClientDailyDownloadUsage? dayRow))
        {
            dayRow = new ClientDailyDownloadUsage
            {
                ClientId = clientId,
                DayKey = dayKey,
                DownloadBytes = addBytes < 0 ? 0 : addBytes,
                LastObservedRxBytes = observedRxBytes,
                LastObservedAtUtc = utcNow,
                CreatedAtUtc = utcNow,
                UpdatedAtUtc = utcNow,
            };
            _db.ClientDailyDownloadUsages.Add(dayRow);
            dailyByClient[clientId] = dayRow;
            return;
        }

        if (addBytes > 0)
        {
            dayRow.DownloadBytes = checked(dayRow.DownloadBytes + addBytes);
        }

        dayRow.LastObservedRxBytes = observedRxBytes;
        dayRow.LastObservedAtUtc = utcNow;
        dayRow.UpdatedAtUtc = utcNow;
    }
}
