using System.Globalization;
using RadaTik.Helpers;

namespace RadaTik.Services.Traffic;

/// <summary>
/// قواعد عدّاد التحميل الشهري للمشترك (توقيت دمشق، تصفير في 1 كل شهر).
/// </summary>
public static class ClientMonthlyDownloadPolicy
{
    private static readonly string[] ArabicMonthNames =
    [
        "كانون الثاني", "شباط", "آذار", "نيسان", "أيار", "حزيران",
        "تموز", "آب", "أيلول", "تشرين الأول", "تشرين الثاني", "كانون الأول",
    ];

    public static string GetMonthKey(DateTime utcNow)
    {
        DateTime local = TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.SpecifyKind(utcNow, DateTimeKind.Utc),
            AppClock.Zone);
        return $"{local.Year:D4}-{local.Month:D2}";
    }

    public static string GetDayKey(DateTime utcNow)
    {
        DateTime local = TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.SpecifyKind(utcNow, DateTimeKind.Utc),
            AppClock.Zone);
        return $"{local.Year:D4}-{local.Month:D2}-{local.Day:D2}";
    }

    public static DateTime GetDamascusLocalDate(DateTime utcNow) =>
        TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.SpecifyKind(utcNow, DateTimeKind.Utc),
            AppClock.Zone).Date;

    public static bool TryParseMonthKey(string? monthKey, out int year, out int month)
    {
        year = 0;
        month = 0;
        if (string.IsNullOrWhiteSpace(monthKey) || monthKey.Length != 7 || monthKey[4] != '-')
        {
            return false;
        }

        return int.TryParse(monthKey.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out year)
            && int.TryParse(monthKey.AsSpan(5, 2), NumberStyles.None, CultureInfo.InvariantCulture, out month)
            && month is >= 1 and <= 12;
    }

    public static string FormatMonthLabelAr(string monthKey)
    {
        if (!TryParseMonthKey(monthKey, out int year, out int month))
        {
            return monthKey;
        }

        return $"{ArabicMonthNames[month - 1]} {year}";
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes < 0)
        {
            bytes = 0;
        }

        string[] units = ["بايت", "ك.ب", "م.ب", "ج.ب", "ت.ب"];
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        string format = unit == 0 ? "0" : (value >= 100 ? "0" : (value >= 10 ? "0.#" : "0.##"));
        return value.ToString(format, CultureInfo.InvariantCulture) + " " + units[unit];
    }

    public static double ToGigabytes(long bytes) =>
        bytes <= 0 ? 0 : bytes / (1024d * 1024d * 1024d);

    /// <summary>
    /// تقدير سرعة التنزيل المناسبة (Mbps) من حجم التحميل خلال أيام القياس.
    /// يُطبَّع إلى شهر 30 يوماً ثم يُسقط على شرائح سرعات شائعة.
    /// </summary>
    public static decimal EstimateNeededMbps(long downloadBytes, int measuredDays)
    {
        int days = Math.Max(1, measuredDays);
        double gbPerMonth = ToGigabytes(downloadBytes) / days * 30d;

        if (gbPerMonth < 20) return 8m;
        if (gbPerMonth < 50) return 16m;
        if (gbPerMonth < 100) return 25m;
        if (gbPerMonth < 200) return 40m;
        if (gbPerMonth < 400) return 50m;
        if (gbPerMonth < 800) return 100m;
        return 200m;
    }

    public static string FormatMbps(decimal mbps)
    {
        if (mbps <= 0)
        {
            return "—";
        }

        return mbps % 1m == 0
            ? $"{mbps:0} Mbps"
            : $"{mbps:0.##} Mbps";
    }

    /// <summary>بداية الشهر التالي بتوقيت دمشق كـ UTC — موعد التصفير التالي.</summary>
    public static DateTime GetNextMonthResetUtc(DateTime utcNow)
    {
        DateTime local = TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.SpecifyKind(utcNow, DateTimeKind.Utc),
            AppClock.Zone);
        DateTime nextLocal = new DateTime(local.Year, local.Month, 1, 0, 0, 0, DateTimeKind.Unspecified)
            .AddMonths(1);
        return TimeZoneInfo.ConvertTimeToUtc(nextLocal, AppClock.Zone);
    }

    /// <summary>
    /// يحسب بايتات التحميل المضافة من فرق عدّاد RX.
    /// عند إعادة تعيين العداد (فصل/إعادة اتصال) نبدأ من الصفر دون خصم سالب.
    /// </summary>
    public static long ComputeDeltaBytes(long? lastObservedRxBytes, long currentRxBytes)
    {
        if (currentRxBytes < 0)
        {
            currentRxBytes = 0;
        }

        if (lastObservedRxBytes is null)
        {
            return 0;
        }

        long previous = lastObservedRxBytes.Value;
        if (previous < 0)
        {
            previous = 0;
        }

        if (currentRxBytes >= previous)
        {
            return currentRxBytes - previous;
        }

        // عدّاد أعيد من الصفر (جلسة جديدة) — نحتسب القيمة الحالية كبداية مشاهدة جديدة.
        return currentRxBytes;
    }

    /// <summary>يفسّر زوج RouterOS بصيغة a/b أو a,b (مثل حقل bytes في /ppp/active).</summary>
    public static bool TryParseSlashPair(string? raw, out long first, out long second)
    {
        first = 0;
        second = 0;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        string s = raw.Trim();
        int sep = s.IndexOf('/');
        if (sep < 0)
        {
            sep = s.IndexOf(',');
        }

        if (sep <= 0 || sep >= s.Length - 1)
        {
            return false;
        }

        if (!long.TryParse(s[..sep].Trim(), System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out first))
        {
            first = 0;
            return false;
        }

        if (!long.TryParse(s[(sep + 1)..].Trim(), System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out second))
        {
            first = 0;
            second = 0;
            return false;
        }

        return true;
    }
}
