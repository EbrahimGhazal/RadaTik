namespace RadaTik.Helpers;

/// <summary>
/// حساب مدة انقطاع المشترك اعتماداً على آخر ظهور في جلسات PPPoE.
/// </summary>
public static class ClientOfflineDuration
{
    /// <summary>لا نكتب LastSeen في كل دورة 12 ثانية؛ يكفي كل بضع دقائق.</summary>
    public static readonly TimeSpan PersistMinInterval = TimeSpan.FromMinutes(5);

    public static bool NeedsPersist(DateTime? lastSeenOnlineUtc, DateTime utcNow)
    {
        if (!lastSeenOnlineUtc.HasValue)
        {
            return true;
        }

        return utcNow - lastSeenOnlineUtc.Value >= PersistMinInterval;
    }

    /// <summary>
    /// مشترك نشط، غير متصل الآن، وآخر ظهور أقدم من <paramref name="minDays"/> يوماً.
    /// من لم يُرصد بعد (null) لا يدخل العدّ حتى لا يظهر كمنقطع منذ أسابيع بالخطأ.
    /// </summary>
    public static bool IsOfflineAtLeast(
        bool isActive,
        bool isCurrentlyConnected,
        DateTime? lastSeenOnlineUtc,
        int minDays,
        DateTime? utcNow = null)
    {
        if (!isActive || isCurrentlyConnected || minDays <= 0 || !lastSeenOnlineUtc.HasValue)
        {
            return false;
        }

        DateTime now = utcNow ?? DateTime.UtcNow;
        return lastSeenOnlineUtc.Value <= now.AddDays(-minDays);
    }

    /// <summary>أيام كاملة منذ آخر ظهور؛ null إن كان متصلاً أو لم يُرصد بعد.</summary>
    public static int? FullOfflineDays(
        bool isCurrentlyConnected,
        DateTime? lastSeenOnlineUtc,
        DateTime? utcNow = null)
    {
        if (isCurrentlyConnected || !lastSeenOnlineUtc.HasValue)
        {
            return null;
        }

        DateTime now = utcNow ?? DateTime.UtcNow;
        TimeSpan age = now - lastSeenOnlineUtc.Value;
        if (age < TimeSpan.Zero)
        {
            return 0;
        }

        return (int)Math.Floor(age.TotalDays);
    }

    /// <summary>نص عربي قصير لمدة الانقطاع (لوحة المشتركين / التلميحات).</summary>
    public static string FormatArabicLabel(
        bool isActive,
        bool isCurrentlyConnected,
        DateTime? lastSeenOnlineUtc,
        DateTime? utcNow = null)
    {
        if (!isActive)
        {
            return string.Empty;
        }

        if (isCurrentlyConnected)
        {
            return "متصل الآن";
        }

        if (!lastSeenOnlineUtc.HasValue)
        {
            return "لم يُرصد بعد";
        }

        DateTime now = utcNow ?? DateTime.UtcNow;
        TimeSpan age = now - lastSeenOnlineUtc.Value;
        if (age < TimeSpan.Zero)
        {
            age = TimeSpan.Zero;
        }

        if (age.TotalMinutes < 60)
        {
            int minutes = Math.Max(1, (int)Math.Floor(age.TotalMinutes));
            return minutes == 1 ? "منذ دقيقة" : $"منذ {minutes} دقيقة";
        }

        if (age.TotalHours < 24)
        {
            int hours = Math.Max(1, (int)Math.Floor(age.TotalHours));
            return hours == 1 ? "منذ ساعة" : $"منذ {hours} ساعة";
        }

        int days = (int)Math.Floor(age.TotalDays);
        return days switch
        {
            1 => "منذ يوم",
            2 => "منذ يومين",
            >= 3 and <= 10 => $"منذ {days} أيام",
            _ => $"منذ {days} يوماً"
        };
    }
}
