namespace RadaTik.Helpers;

/// <summary>اشتقاق علامات التجديد من LastRenewalDate دون عمود منفصل.</summary>
public static class ClientRenewalMarkers
{
    public const string SelfRenewalOperationType = "SelfRenewal";
    public const string SmartPayRenewalOperationType = "SmartPayRenewal";

    /// <summary>أقصى مدة تفعيل مجاملاتي (3 أو 5 أيام) — لحماية الفصل التلقائي.</summary>
    public const int MaxCourtesyAccessDays = 5;

    public static bool IsRenewedThisMonth(DateTime? lastRenewalDate, DateTime? now = null)
    {
        if (!lastRenewalDate.HasValue)
        {
            return false;
        }

        DateTime n = now ?? DateTime.Now;
        DateTime d = lastRenewalDate.Value;
        return d.Year == n.Year && d.Month == n.Month;
    }

    /// <summary>
    /// تفعيل مجاملاتي مؤقت: لا يُعدّ تجديداً شهرياً، ويحمي من الفصل التلقائي حتى انتهاء النافذة.
    /// </summary>
    public static bool IsWithinCourtesyAccessWindow(DateTime? lastCourtesyExtensionAt, DateTime? now = null)
    {
        if (!lastCourtesyExtensionAt.HasValue)
        {
            return false;
        }

        DateTime n = now ?? DateTime.Now;
        return lastCourtesyExtensionAt.Value.AddDays(MaxCourtesyAccessDays) > n;
    }
}
