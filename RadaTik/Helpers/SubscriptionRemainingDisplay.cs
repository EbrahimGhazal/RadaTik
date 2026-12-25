namespace RadaTik.Helpers;

/// <summary>
/// عرض الوقت المتبقي للاشتراك: أيام كاملة عادةً، وساعات/دقائق في اليوم الأخير لزيادة الدقة.
/// </summary>
public static class SubscriptionRemainingDisplay
{
    public sealed record Result(
        string Text,
        string Title,
        string Tone,
        int CalendarDays,
        bool UsesClockPrecision);

    public static Result? FromExpiration(DateTime? accountExpirationDate, DateTime? now = null, int cutoffMinutes = SubscriptionCutoff.DefaultMinutes)
    {
        if (!accountExpirationDate.HasValue)
        {
            return null;
        }

        DateTime current = now ?? SubscriptionCutoff.Now();
        DateTime expiration = accountExpirationDate.Value;
        DateTime deadline = SubscriptionCutoff.ResolveDeadline(expiration, cutoffMinutes);
        int calendarDays = (deadline.Date - current.Date).Days;
        TimeSpan remaining = deadline - current;

        if (remaining > TimeSpan.FromHours(24))
        {
            int days = Math.Max(calendarDays, 1);
            return new Result(
                Text: FormatDays(days),
                Title: $"{days} يوم متبقية حتى {SubscriptionCutoff.Format(cutoffMinutes)}",
                Tone: days <= 3 ? "warning" : "success",
                CalendarDays: days,
                UsesClockPrecision: false);
        }

        if (remaining > TimeSpan.Zero)
        {
            int totalHours = (int)Math.Floor(remaining.TotalHours);
            int minutes = remaining.Minutes;
            if (remaining.Seconds > 0 || remaining.Milliseconds > 0)
            {
                // لا نعرض الثواني؛ نقرّب للأعلى بالدقيقة إن بقي جزء من دقيقة.
                if (minutes < 59)
                {
                    minutes += 1;
                }
                else if (totalHours >= 0)
                {
                    totalHours += 1;
                    minutes = 0;
                }
            }

            if (totalHours <= 0 && minutes <= 0)
            {
                minutes = 1;
            }

            string text = totalHours > 0
                ? $"{totalHours}س {minutes:00}د"
                : $"{minutes}د";

            string title = totalHours > 0
                ? $"متبقي {totalHours} ساعة و {minutes} دقيقة (حتى {SubscriptionCutoff.Format(cutoffMinutes)})"
                : $"متبقي {minutes} دقيقة (حتى {SubscriptionCutoff.Format(cutoffMinutes)})";

            return new Result(
                Text: text,
                Title: title,
                Tone: "warning",
                CalendarDays: 0,
                UsesClockPrecision: true);
        }

        // منتهٍ
        if (calendarDays < 0)
        {
            return new Result(
                Text: FormatDays(calendarDays),
                Title: $"منتهٍ منذ {Math.Abs(calendarDays)} يوم",
                Tone: "danger",
                CalendarDays: calendarDays,
                UsesClockPrecision: false);
        }

        return new Result(
            Text: FormatDays(0),
            Title: "انتهى الاشتراك",
            Tone: "danger",
            CalendarDays: 0,
            UsesClockPrecision: false);
    }

    /// <summary>عرض أيام المتبقي/المنتهي بخانتين (مثال: 04، 12، -02).</summary>
    private static string FormatDays(int days) =>
        days.ToString("00", System.Globalization.CultureInfo.InvariantCulture);
}
