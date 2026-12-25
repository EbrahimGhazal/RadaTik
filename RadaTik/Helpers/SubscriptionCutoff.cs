using Microsoft.EntityFrameworkCore;

namespace RadaTik.Helpers;

/// <summary>
/// وقت فصل الاشتراك الموحّد للشركة. يحدده مدير الشبكة، ويُطبَّق على تاريخ الانتهاء لكل المشتركين.
/// القيمة بالدقائق من منتصف الليل (0–1439). الافتراضي 23:59.
/// </summary>
public static class SubscriptionCutoff
{
    public const int DefaultMinutes = (23 * 60) + 59;

    /// <summary>ساعة الشبكة: دمشق عبر <see cref="AppClock"/> حتى لو كانت ساعة الخادم UTC.</summary>
    public static TimeZoneInfo Zone => AppClock.Zone;

    public static DateTime Now() => AppClock.Now;

    public static int Normalize(int minutes)
    {
        if (minutes < 0)
        {
            return 0;
        }

        if (minutes > DefaultMinutes)
        {
            return DefaultMinutes;
        }

        return minutes;
    }

    public static TimeSpan ToTime(int minutes) => TimeSpan.FromMinutes(Normalize(minutes));

    public static string Format(int minutes)
    {
        TimeSpan time = ToTime(minutes);
        return $"{time.Hours:00}:{time.Minutes:00}";
    }

    public static bool TryParse(string? value, out int minutes)
    {
        minutes = DefaultMinutes;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        string text = value.Trim();
        if (!TimeSpan.TryParseExact(text, @"hh\:mm", System.Globalization.CultureInfo.InvariantCulture, out TimeSpan time)
            && !TimeSpan.TryParseExact(text, @"h\:mm", System.Globalization.CultureInfo.InvariantCulture, out time)
            && !TimeSpan.TryParseExact(text, @"hh\:mm\:ss", System.Globalization.CultureInfo.InvariantCulture, out time))
        {
            return false;
        }

        if (time < TimeSpan.Zero || time >= TimeSpan.FromDays(1))
        {
            return false;
        }

        minutes = Normalize((int)time.TotalMinutes);
        return true;
    }

    /// <summary>
    /// الموعد الفعلي = تاريخ الانتهاء + وقت الفصل الخاص بالشركة، بغض النظر عن الوقت المخزّن (غالباً 00:00).
    /// </summary>
    public static DateTime ResolveDeadline(DateTime expiration, int cutoffMinutes) =>
        expiration.Date.Add(ToTime(cutoffMinutes));

    public static async Task<int> LoadCompanyMinutesAsync(
        Data.ApplicationDbContext db,
        int networkId,
        CancellationToken ct = default)
    {
        int companyId = await CompanyFinancialHelper.ResolveCompanyNetworkIdAsync(db, networkId, ct);
        int? minutes = await db.Networks.AsNoTracking()
            .Where(n => n.Id == companyId)
            .Select(n => (int?)n.SubscriptionCutoffMinutes)
            .FirstOrDefaultAsync(ct);
        return Normalize(minutes ?? DefaultMinutes);
    }

    public static int ReadStoredMinutes(object? value)
    {
        if (value == null)
        {
            return DefaultMinutes;
        }

        try
        {
            return Normalize(Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture));
        }
        catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException)
        {
            return DefaultMinutes;
        }
    }
}
