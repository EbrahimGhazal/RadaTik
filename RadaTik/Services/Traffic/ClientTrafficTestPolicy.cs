using RadaTik.Helpers;

namespace RadaTik.Services.Traffic;

/// <summary>
/// قواعد اختبار سرعة المشترك: مدة، فترة انتظار، وأول اختبار يومي مجاني.
/// </summary>
public static class ClientTrafficTestPolicy
{
    public static DateTime GetDamascusDayStartUtc(DateTime utcNow)
    {
        DateTime local = TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.SpecifyKind(utcNow, DateTimeKind.Utc),
            AppClock.Zone);
        DateTime dayStartLocal = DateTime.SpecifyKind(local.Date, DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(dayStartLocal, AppClock.Zone);
    }

    public static decimal ResolveChargeAmount(bool hadTestToday, decimal paidAmount)
    {
        if (paidAmount < 0)
        {
            paidAmount = 0m;
        }

        return hadTestToday ? paidAmount : 0m;
    }

    public static DateTime GetNextEligibleUtc(DateTime startedAtUtc, int cooldownMinutes)
    {
        int minutes = Math.Clamp(cooldownMinutes, 1, 10_080);
        return startedAtUtc.AddMinutes(minutes);
    }
}
