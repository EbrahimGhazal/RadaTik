using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;

namespace RadaTik.Services;

public sealed class SubscriberActivitySessionRow
{
    public long Id { get; init; }
    public SubscriberActivityChannel Channel { get; init; }
    public string ChannelLabel { get; init; } = string.Empty;
    public DateTime StartedAtUtc { get; init; }
    public DateTime? EndedAtUtc { get; init; }
    public bool IsOpen { get; init; }
    public string? Source { get; init; }
    public string? SourceLabel { get; init; }
    public string? EndReason { get; init; }
    public double DurationHours { get; init; }
    public string DurationLabel { get; init; } = string.Empty;
    public int? MikroTikServerId { get; init; }
}

/// <summary>
/// قطعة من شريط الحضور: متصل (أخضر) أو منفصل (أحمر) أو متبقٍ من اليوم (رمادي).
/// </summary>
public sealed class SubscriberPresenceStripSegment
{
    public DateTime StartUtc { get; init; }
    public DateTime EndUtc { get; init; }
    public bool IsOnline { get; init; }
    /// <summary>جزء لم يمر بعد من النافذة (خصوصاً بقية اليوم المحدد).</summary>
    public bool IsFuture { get; init; }
    public double PercentOfWindow { get; init; }
    public string DurationLabel { get; init; } = string.Empty;
}

public sealed class SubscriberActivitySummary
{
    public int WindowDays { get; init; } = 30;
    public DateTime WindowStartUtc { get; init; }
    public DateTime WindowEndUtc { get; init; }
    public string WindowLabel { get; init; } = "آخر 30 يوماً";
    public string FilterMode { get; init; } = "month";
    public bool IsAppOnline { get; init; }
    public bool IsInternetOnline { get; init; }
    public DateTime? LastSeenOnlineUtc { get; init; }
    public int AppActiveDays { get; init; }
    public double AppHours { get; init; }
    public string AppHoursLabel { get; init; } = "0 س";
    public int InternetActiveDays { get; init; }
    public double InternetHours { get; init; }
    public string InternetHoursLabel { get; init; } = "0 س";
    public IReadOnlyList<SubscriberActivitySessionRow> RecentSessions { get; init; } =
        Array.Empty<SubscriberActivitySessionRow>();
    public IReadOnlyList<SubscriberPresenceStripSegment> InternetPresenceStrip { get; init; } =
        Array.Empty<SubscriberPresenceStripSegment>();
}

/// <summary>
/// فلترة شريط الحضور: يوم / شهر / بين تاريخين (بالتوقيت UTC لتاريخ تقويمي).
/// </summary>
public static class SubscriberPresenceFilter
{
    public const string ModeDay = "day";
    public const string ModeMonth = "month";
    public const string ModeRange = "range";
    public const int MaxRangeDays = 366;

    public sealed record ResolvedWindow(
        string Mode,
        DateTime StartUtc,
        DateTime EndUtc,
        string Label,
        int WindowDays,
        DateOnly? Day,
        string? Month,
        DateOnly? From,
        DateOnly? To,
        /// <summary>نهاية التجميع الفعلي (لا يتجاوز الآن) — للساعات/الأيام دون الجزء الرمادي.</summary>
        DateTime ActivityEndUtc);

    /// <summary>
    /// يحوّل منتصف ليل تقويمي بتوقيت دمشق إلى UTC.
    /// </summary>
    public static DateTime DamascusDateToUtc(DateOnly date) =>
        TimeZoneInfo.ConvertTimeToUtc(
            DateTime.SpecifyKind(date.ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified),
            AppClock.Zone);

    public static ResolvedWindow Resolve(
        string? mode,
        DateOnly? day,
        string? month,
        DateOnly? from,
        DateOnly? to,
        DateTime? utcNow = null)
    {
        DateTime now = utcNow ?? DateTime.UtcNow;
        if (now.Kind == DateTimeKind.Unspecified)
        {
            now = DateTime.SpecifyKind(now, DateTimeKind.Utc);
        }
        else if (now.Kind == DateTimeKind.Local)
        {
            now = now.ToUniversalTime();
        }

        DateOnly todayDamascus = DateOnly.FromDateTime(AppClock.ToDamascus(now));

        string normalized = (mode ?? ModeMonth).Trim().ToLowerInvariant();
        if (normalized is not (ModeDay or ModeMonth or ModeRange))
        {
            normalized = ModeMonth;
        }

        DateTime start;
        DateTime end;
        string label;
        DateOnly? resolvedDay = day;
        string? resolvedMonth = month;
        DateOnly? resolvedFrom = from;
        DateOnly? resolvedTo = to;

        if (normalized == ModeDay)
        {
            // يوم تقويمي بتوقيت دمشق (00:00→24:00 دمشق) وليس يوم UTC.
            DateOnly d = day ?? todayDamascus;
            resolvedDay = d;
            start = DamascusDateToUtc(d);
            end = DamascusDateToUtc(d.AddDays(1));
            label = $"يوم {d:yyyy/MM/dd}";
        }
        else if (normalized == ModeRange)
        {
            DateOnly startDay = from ?? todayDamascus.AddDays(-6);
            DateOnly endDay = to ?? todayDamascus;
            if (endDay < startDay)
            {
                (startDay, endDay) = (endDay, startDay);
            }

            if ((endDay.ToDateTime(TimeOnly.MinValue) - startDay.ToDateTime(TimeOnly.MinValue)).TotalDays > MaxRangeDays)
            {
                startDay = endDay.AddDays(-(MaxRangeDays - 1));
            }

            resolvedFrom = startDay;
            resolvedTo = endDay;
            start = DamascusDateToUtc(startDay);
            end = DamascusDateToUtc(endDay.AddDays(1));
            label = startDay == endDay
                ? $"يوم {startDay:yyyy/MM/dd}"
                : $"من {startDay:yyyy/MM/dd} إلى {endDay:yyyy/MM/dd}";
        }
        else
        {
            // month — حدود الشهر بتوقيت دمشق
            int year;
            int monthNum;
            if (!string.IsNullOrWhiteSpace(month)
                && DateTime.TryParseExact(
                    month.Trim(),
                    "yyyy-MM",
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None,
                    out DateTime parsedMonth))
            {
                year = parsedMonth.Year;
                monthNum = parsedMonth.Month;
            }
            else
            {
                DateTime damascusNow = AppClock.ToDamascus(now);
                year = damascusNow.Year;
                monthNum = damascusNow.Month;
            }

            resolvedMonth = $"{year:D4}-{monthNum:D2}";
            DateOnly monthStart = new(year, monthNum, 1);
            start = DamascusDateToUtc(monthStart);
            end = DamascusDateToUtc(monthStart.AddMonths(1));
            label = $"شهر {resolvedMonth}";
        }

        // أبقِ النافذة التقويمية كاملة للشريط (يوم/شهر/نطاق)؛ الجزء بعد الآن يُعرض رمادياً.
        // الإحصاءات تُحسب حتى ActivityEndUtc فقط.
        if (end <= start)
        {
            // يوم/شهر مستقبلي فارغ منطقياً — ساعة واحدة حتى لا ينكسر العرض.
            start = now.AddHours(-1);
            end = now.AddHours(1);
            if (end <= start)
            {
                end = start.AddHours(1);
            }

            label = "آخر ساعة";
        }

        DateTime activityEnd = end > now ? now : end;
        if (activityEnd < start)
        {
            activityEnd = start;
        }

        int windowDays = Math.Max(1, (int)Math.Ceiling((end - start).TotalDays));
        return new ResolvedWindow(
            normalized,
            start,
            end,
            label,
            windowDays,
            resolvedDay,
            resolvedMonth,
            resolvedFrom,
            resolvedTo,
            activityEnd);
    }
}

public interface ISubscriberActivityService
{
    Task RecordAppLoginAsync(
        int clientId,
        string? applicationUserId,
        string source,
        string? ipAddress,
        string? userAgent,
        CancellationToken ct = default);

    Task RecordAppLogoutAsync(
        int clientId,
        string? applicationUserId,
        CancellationToken ct = default);

    Task SyncInternetPresenceAsync(
        IReadOnlyCollection<int> companyClientIds,
        IReadOnlyDictionary<int, HashSet<int>> connectedByClient,
        CancellationToken ct = default);

    Task<SubscriberActivitySummary> GetSummaryAsync(
        int clientId,
        DateTime? lastSeenOnlineUtc,
        int windowDays = 30,
        CancellationToken ct = default);

    Task<SubscriberActivitySummary> GetSummaryAsync(
        int clientId,
        DateTime? lastSeenOnlineUtc,
        DateTime windowStartUtc,
        DateTime windowEndUtc,
        string? windowLabel = null,
        string? filterMode = null,
        CancellationToken ct = default);
}

public sealed class SubscriberActivityService(ApplicationDbContext context) : ISubscriberActivityService
{
    public const int DefaultWindowDays = 30;
    private const int MaxRecentSessions = 80;

    private readonly ApplicationDbContext _context = context;

    public async Task RecordAppLoginAsync(
        int clientId,
        string? applicationUserId,
        string source,
        string? ipAddress,
        string? userAgent,
        CancellationToken ct = default)
    {
        if (clientId <= 0)
        {
            return;
        }

        DateTime now = DateTime.UtcNow;
        await CloseOpenAppSessionsAsync(clientId, applicationUserId, now, "replaced", ct);

        _context.SubscriberActivitySessions.Add(new SubscriberActivitySession
        {
            ClientId = clientId,
            Channel = SubscriberActivityChannel.App,
            StartedAtUtc = now,
            Source = Truncate(source, 32),
            ApplicationUserId = Truncate(applicationUserId, 450),
            IpAddress = Truncate(ipAddress, 64),
            UserAgent = Truncate(userAgent, 256)
        });

        await _context.SaveChangesAsync(ct);
    }

    public async Task RecordAppLogoutAsync(
        int clientId,
        string? applicationUserId,
        CancellationToken ct = default)
    {
        if (clientId <= 0)
        {
            return;
        }

        await CloseOpenAppSessionsAsync(clientId, applicationUserId, DateTime.UtcNow, "logout", ct);
        await _context.SaveChangesAsync(ct);
    }

    public async Task SyncInternetPresenceAsync(
        IReadOnlyCollection<int> companyClientIds,
        IReadOnlyDictionary<int, HashSet<int>> connectedByClient,
        CancellationToken ct = default)
    {
        if (companyClientIds.Count == 0)
        {
            return;
        }

        DateTime now = DateTime.UtcNow;
        List<int> clientIds = companyClientIds.Distinct().ToList();
        HashSet<int> connectedIds = connectedByClient.Keys.ToHashSet();

        List<SubscriberActivitySession> openSessions = await _context.SubscriberActivitySessions
            .Where(s =>
                s.Channel == SubscriberActivityChannel.Internet
                && s.EndedAtUtc == null
                && clientIds.Contains(s.ClientId))
            .ToListAsync(ct);

        HashSet<int> alreadyOpen = [];
        foreach (SubscriberActivitySession session in openSessions)
        {
            if (connectedIds.Contains(session.ClientId))
            {
                alreadyOpen.Add(session.ClientId);
                if (connectedByClient.TryGetValue(session.ClientId, out HashSet<int>? servers)
                    && servers.Count > 0)
                {
                    int primary = servers.Min();
                    if (session.MikroTikServerId != primary)
                    {
                        session.MikroTikServerId = primary;
                    }
                }

                continue;
            }

            session.EndedAtUtc = now;
            session.EndReason = "disconnect";
        }

        foreach (int clientId in connectedIds)
        {
            if (alreadyOpen.Contains(clientId))
            {
                continue;
            }

            int? serverId = null;
            if (connectedByClient.TryGetValue(clientId, out HashSet<int>? servers) && servers.Count > 0)
            {
                serverId = servers.Min();
            }

            _context.SubscriberActivitySessions.Add(new SubscriberActivitySession
            {
                ClientId = clientId,
                Channel = SubscriberActivityChannel.Internet,
                StartedAtUtc = now,
                Source = "pppoe",
                MikroTikServerId = serverId
            });
        }

        await _context.SaveChangesAsync(ct);
    }

    public Task<SubscriberActivitySummary> GetSummaryAsync(
        int clientId,
        DateTime? lastSeenOnlineUtc,
        int windowDays = DefaultWindowDays,
        CancellationToken ct = default)
    {
        int days = windowDays <= 0 ? DefaultWindowDays : windowDays;
        DateTime now = DateTime.UtcNow;
        return GetSummaryAsync(
            clientId,
            lastSeenOnlineUtc,
            now.AddDays(-days),
            now,
            $"آخر {days} يوماً",
            "days",
            ct);
    }

    public async Task<SubscriberActivitySummary> GetSummaryAsync(
        int clientId,
        DateTime? lastSeenOnlineUtc,
        DateTime windowStartUtc,
        DateTime windowEndUtc,
        string? windowLabel = null,
        string? filterMode = null,
        CancellationToken ct = default)
    {
        DateTime now = DateTime.UtcNow;
        DateTime displayStart = windowStartUtc.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(windowStartUtc, DateTimeKind.Utc)
            : windowStartUtc.ToUniversalTime();
        DateTime displayEnd = windowEndUtc.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(windowEndUtc, DateTimeKind.Utc)
            : windowEndUtc.ToUniversalTime();

        if (displayEnd <= displayStart)
        {
            displayStart = now.AddHours(-1);
            displayEnd = now;
        }

        // الإحصاءات والجلسات حتى الآن فقط؛ الشريط يعرض كامل النافذة (رمادي للمتبقي).
        DateTime activityEnd = displayEnd > now ? now : displayEnd;
        if (activityEnd < displayStart)
        {
            activityEnd = displayStart;
        }

        List<SubscriberActivitySession> sessions = await _context.SubscriberActivitySessions
            .AsNoTracking()
            .Where(s =>
                s.ClientId == clientId
                && (s.EndedAtUtc == null || s.EndedAtUtc >= displayStart)
                && s.StartedAtUtc <= activityEnd)
            .OrderByDescending(s => s.StartedAtUtc)
            .Take(400)
            .ToListAsync(ct);

        bool appOnline = await _context.SubscriberActivitySessions.AsNoTracking()
            .AnyAsync(
                s => s.ClientId == clientId
                    && s.Channel == SubscriberActivityChannel.App
                    && s.EndedAtUtc == null,
                ct);
        bool internetOnline = await _context.SubscriberActivitySessions.AsNoTracking()
            .AnyAsync(
                s => s.ClientId == clientId
                    && s.Channel == SubscriberActivityChannel.Internet
                    && s.EndedAtUtc == null,
                ct);

        (int appDays, double appHours) = Aggregate(sessions, SubscriberActivityChannel.App, displayStart, activityEnd);
        (int netDays, double netHours) = Aggregate(sessions, SubscriberActivityChannel.Internet, displayStart, activityEnd);

        List<SubscriberActivitySessionRow> recent = sessions
            .Take(MaxRecentSessions)
            .Select(s => MapRow(s, activityEnd))
            .ToList();

        IReadOnlyList<SubscriberPresenceStripSegment> internetStrip = BuildPresenceStrip(
            sessions,
            SubscriberActivityChannel.Internet,
            displayStart,
            displayEnd,
            elapsedUntilUtc: now);

        int windowDays = Math.Max(1, (int)Math.Ceiling((displayEnd - displayStart).TotalDays));

        return new SubscriberActivitySummary
        {
            WindowDays = windowDays,
            WindowStartUtc = displayStart,
            WindowEndUtc = displayEnd,
            WindowLabel = string.IsNullOrWhiteSpace(windowLabel) ? $"نافذة {windowDays} يوم" : windowLabel.Trim(),
            FilterMode = string.IsNullOrWhiteSpace(filterMode) ? "custom" : filterMode.Trim(),
            IsAppOnline = appOnline,
            IsInternetOnline = internetOnline,
            LastSeenOnlineUtc = lastSeenOnlineUtc,
            AppActiveDays = appDays,
            AppHours = Math.Round(appHours, 1),
            AppHoursLabel = FormatHoursLabel(appHours),
            InternetActiveDays = netDays,
            InternetHours = Math.Round(netHours, 1),
            InternetHoursLabel = FormatHoursLabel(netHours),
            RecentSessions = recent,
            InternetPresenceStrip = internetStrip
        };
    }

    /// <summary>
    /// يبني شريطاً زمنياً: أخضر/أحمر للمنقضي، ورمادي (IsFuture) لما تبقّى من النافذة بعد الآن.
    /// </summary>
    public static IReadOnlyList<SubscriberPresenceStripSegment> BuildPresenceStrip(
        IReadOnlyList<SubscriberActivitySession> sessions,
        SubscriberActivityChannel channel,
        DateTime windowStartUtc,
        DateTime windowEndUtc,
        DateTime? elapsedUntilUtc = null)
    {
        if (windowEndUtc <= windowStartUtc)
        {
            return Array.Empty<SubscriberPresenceStripSegment>();
        }

        DateTime elapsedUntil = elapsedUntilUtc ?? windowEndUtc;
        if (elapsedUntil.Kind == DateTimeKind.Unspecified)
        {
            elapsedUntil = DateTime.SpecifyKind(elapsedUntil, DateTimeKind.Utc);
        }
        else if (elapsedUntil.Kind == DateTimeKind.Local)
        {
            elapsedUntil = elapsedUntil.ToUniversalTime();
        }

        if (elapsedUntil < windowStartUtc)
        {
            elapsedUntil = windowStartUtc;
        }

        if (elapsedUntil > windowEndUtc)
        {
            elapsedUntil = windowEndUtc;
        }

        double totalMs = (windowEndUtc - windowStartUtc).TotalMilliseconds;
        if (totalMs <= 0)
        {
            return Array.Empty<SubscriberPresenceStripSegment>();
        }

        List<SubscriberPresenceStripSegment> segments = [];

        void Append(DateTime start, DateTime end, bool isOnline, bool isFuture)
        {
            if (end <= start)
            {
                return;
            }

            double pct = Math.Round(100.0 * (end - start).TotalMilliseconds / totalMs, 4);
            if (pct <= 0)
            {
                return;
            }

            segments.Add(new SubscriberPresenceStripSegment
            {
                StartUtc = start,
                EndUtc = end,
                IsOnline = isOnline && !isFuture,
                IsFuture = isFuture,
                PercentOfWindow = pct,
                DurationLabel = FormatHoursLabel((end - start).TotalHours)
            });
        }

        if (elapsedUntil <= windowStartUtc)
        {
            Append(windowStartUtc, windowEndUtc, isOnline: false, isFuture: true);
            return segments;
        }

        List<(DateTime Start, DateTime End)> online = [];
        foreach (SubscriberActivitySession session in sessions)
        {
            if (session.Channel != channel)
            {
                continue;
            }

            DateTime start = session.StartedAtUtc < windowStartUtc ? windowStartUtc : session.StartedAtUtc;
            DateTime end = session.EndedAtUtc ?? elapsedUntil;
            if (end > elapsedUntil)
            {
                end = elapsedUntil;
            }

            if (end <= start)
            {
                continue;
            }

            online.Add((start, end));
        }

        online.Sort((a, b) => a.Start.CompareTo(b.Start));
        List<(DateTime Start, DateTime End)> merged = [];
        foreach ((DateTime Start, DateTime End) interval in online)
        {
            if (merged.Count == 0 || interval.Start > merged[^1].End)
            {
                merged.Add(interval);
                continue;
            }

            (DateTime Start, DateTime End) last = merged[^1];
            if (interval.End > last.End)
            {
                merged[^1] = (last.Start, interval.End);
            }
        }

        DateTime cursor = windowStartUtc;
        foreach ((DateTime Start, DateTime End) interval in merged)
        {
            if (interval.Start > cursor)
            {
                Append(cursor, interval.Start, isOnline: false, isFuture: false);
            }

            Append(interval.Start, interval.End, isOnline: true, isFuture: false);
            cursor = interval.End > cursor ? interval.End : cursor;
        }

        if (cursor < elapsedUntil)
        {
            Append(cursor, elapsedUntil, isOnline: false, isFuture: false);
        }

        if (elapsedUntil < windowEndUtc)
        {
            Append(elapsedUntil, windowEndUtc, isOnline: false, isFuture: true);
        }

        if (segments.Count == 0)
        {
            Append(windowStartUtc, windowEndUtc, isOnline: false, isFuture: elapsedUntil < windowEndUtc);
        }

        return segments;
    }

    private async Task CloseOpenAppSessionsAsync(
        int clientId,
        string? applicationUserId,
        DateTime endedAtUtc,
        string reason,
        CancellationToken ct)
    {
        IQueryable<SubscriberActivitySession> query = _context.SubscriberActivitySessions
            .Where(s =>
                s.ClientId == clientId
                && s.Channel == SubscriberActivityChannel.App
                && s.EndedAtUtc == null);

        if (!string.IsNullOrWhiteSpace(applicationUserId))
        {
            string uid = applicationUserId;
            query = query.Where(s => s.ApplicationUserId == null || s.ApplicationUserId == uid);
        }

        List<SubscriberActivitySession> open = await query.ToListAsync(ct);
        foreach (SubscriberActivitySession session in open)
        {
            session.EndedAtUtc = endedAtUtc;
            session.EndReason = reason;
        }
    }

    private static (int ActiveDays, double Hours) Aggregate(
        IReadOnlyList<SubscriberActivitySession> sessions,
        SubscriberActivityChannel channel,
        DateTime windowStart,
        DateTime now)
    {
        HashSet<DateOnly> days = [];
        double hours = 0;

        foreach (SubscriberActivitySession session in sessions)
        {
            if (session.Channel != channel)
            {
                continue;
            }

            DateTime start = session.StartedAtUtc < windowStart ? windowStart : session.StartedAtUtc;
            DateTime end = session.EndedAtUtc ?? now;
            if (end > now)
            {
                end = now;
            }

            if (end <= start)
            {
                continue;
            }

            hours += (end - start).TotalHours;

            DateOnly cursor = DateOnly.FromDateTime(start);
            DateOnly last = DateOnly.FromDateTime(end);
            while (cursor <= last)
            {
                days.Add(cursor);
                cursor = cursor.AddDays(1);
            }
        }

        return (days.Count, hours);
    }

    private static SubscriberActivitySessionRow MapRow(SubscriberActivitySession session, DateTime now)
    {
        DateTime end = session.EndedAtUtc ?? now;
        double hours = Math.Max(0, (end - session.StartedAtUtc).TotalHours);
        return new SubscriberActivitySessionRow
        {
            Id = session.Id,
            Channel = session.Channel,
            ChannelLabel = session.Channel == SubscriberActivityChannel.App ? "تطبيق" : "إنترنت",
            StartedAtUtc = session.StartedAtUtc,
            EndedAtUtc = session.EndedAtUtc,
            IsOpen = session.EndedAtUtc == null,
            Source = session.Source,
            SourceLabel = SourceLabel(session.Source),
            EndReason = EndReasonLabel(session.EndReason),
            DurationHours = Math.Round(hours, 2),
            DurationLabel = FormatHoursLabel(hours),
            MikroTikServerId = session.MikroTikServerId
        };
    }

    public static string FormatHoursLabel(double hours)
    {
        if (hours < 0)
        {
            hours = 0;
        }

        int totalMinutes = (int)Math.Round(hours * 60);
        int d = totalMinutes / (60 * 24);
        int h = (totalMinutes % (60 * 24)) / 60;
        int m = totalMinutes % 60;

        if (d > 0)
        {
            return $"{d}ي {h}س";
        }

        if (h > 0)
        {
            return m > 0 ? $"{h}س {m}د" : $"{h}س";
        }

        return $"{m}د";
    }

    private static string? SourceLabel(string? source) => source switch
    {
        "web" => "ويب",
        "native" => "تطبيق جوال",
        "spa" => "واجهة /app",
        "pppoe" => "PPPoE",
        _ => source
    };

    private static string? EndReasonLabel(string? reason) => reason switch
    {
        "logout" => "خروج",
        "disconnect" => "انقطاع",
        "replaced" => "جلسة جديدة",
        _ => reason
    };

    private static string? Truncate(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        string trimmed = value.Trim();
        return trimmed.Length <= max ? trimmed : trimmed[..max];
    }
}
