using RadaTik.Models;

namespace RadaTik.Helpers;

/// <summary>حساب مدة ونافذة التواصل الاستباقي للمنقطعين.</summary>
public static class OfflineOutreachThreshold
{
    public static TimeSpan ToTimeSpan(int value, OfflineThresholdUnit unit)
    {
        int v = Math.Clamp(value, 1, 720);
        return unit switch
        {
            OfflineThresholdUnit.Hour => TimeSpan.FromHours(v),
            OfflineThresholdUnit.Month => TimeSpan.FromDays(v * 30),
            _ => TimeSpan.FromDays(v)
        };
    }

    public static DateTime CutoffUtc(int value, OfflineThresholdUnit unit, DateTime? utcNow = null)
    {
        DateTime now = utcNow ?? DateTime.UtcNow;
        return now - ToTimeSpan(value, unit);
    }

    /// <summary>مزامنة عمود الأيام القديم من القيمة+الوحدة.</summary>
    public static int SyncLegacyDays(int value, OfflineThresholdUnit unit)
    {
        TimeSpan span = ToTimeSpan(value, unit);
        int days = (int)Math.Ceiling(span.TotalDays);
        return Math.Clamp(Math.Max(1, days), 1, 30);
    }

    /// <summary>نافذة ساعات دمشق [start, end). إن تساوتا تُعتبر النافذة طوال اليوم.</summary>
    public static bool IsWithinOutreachWindow(DateTime damascusNow, int startHour, int endHour)
    {
        int start = Math.Clamp(startHour, 0, 23);
        int end = Math.Clamp(endHour, 0, 23);
        if (start == end)
        {
            return true;
        }

        int hour = damascusNow.Hour;
        if (start < end)
        {
            return hour >= start && hour < end;
        }

        return hour >= start || hour < end;
    }

    public static string FormatThresholdArabic(int value, OfflineThresholdUnit unit)
    {
        int v = Math.Clamp(value, 1, 720);
        return unit switch
        {
            OfflineThresholdUnit.Hour => v == 1 ? "ساعة واحدة" : $"{v} ساعة",
            OfflineThresholdUnit.Month => v == 1 ? "شهر واحد" : $"{v} شهر",
            _ => v == 1 ? "يوم واحد" : v == 2 ? "يومين" : $"{v} يوم"
        };
    }
}
