namespace RadaTik.Helpers;

/// <summary>
/// عتبة تصعيد طلبات تغذية محفظة الشركة لدى مدير/موظف النظام.
/// </summary>
public static class CompanyWalletFundingSla
{
    public static readonly TimeSpan PendingEscalationAfter = TimeSpan.FromMinutes(30);

    public static bool IsOverdue(DateTime requestedAt, DateTime? now = null)
    {
        DateTime clock = now ?? DateTime.Now;
        return clock - requestedAt >= PendingEscalationAfter;
    }

    public static TimeSpan WaitingAge(DateTime requestedAt, DateTime? now = null)
    {
        DateTime clock = now ?? DateTime.Now;
        TimeSpan age = clock - requestedAt;
        return age < TimeSpan.Zero ? TimeSpan.Zero : age;
    }

    public static string FormatWaitingAge(DateTime requestedAt, DateTime? now = null)
    {
        TimeSpan age = WaitingAge(requestedAt, now);
        if (age.TotalMinutes < 1)
        {
            return "أقل من دقيقة";
        }

        if (age.TotalHours < 1)
        {
            return $"{(int)age.TotalMinutes} دقيقة";
        }

        if (age.TotalDays < 1)
        {
            int hours = (int)age.TotalHours;
            int mins = age.Minutes;
            return mins > 0 ? $"{hours} ساعة و{mins} د" : $"{hours} ساعة";
        }

        int days = (int)age.TotalDays;
        int remHours = age.Hours;
        return remHours > 0 ? $"{days} يوم و{remHours} س" : $"{days} يوم";
    }
}
