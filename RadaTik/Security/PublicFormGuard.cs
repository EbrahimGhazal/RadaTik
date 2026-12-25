namespace RadaTik.Security;

/// <summary>
/// يرفض الإرسال الآلي على النماذج العامة: حقل مخفي يجب أن يبقى فارغاً، ووقت فتح النموذج يجب أن يكون بشرياً.
/// </summary>
public static class PublicFormGuard
{
    public const string HoneypotField = "rt_company_website";
    public const string OpenedAtField = "rt_form_opened_at";

    public static readonly TimeSpan MinimumFillTime = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan MaximumAge = TimeSpan.FromHours(12);

    public static bool IsAutomated(HttpRequest request, out string reason)
    {
        if (!string.IsNullOrWhiteSpace(request.Form[HoneypotField]))
        {
            reason = "honeypot";
            return true;
        }

        if (!long.TryParse(request.Form[OpenedAtField], out long openedUnixMs))
        {
            reason = "missing-stamp";
            return true;
        }

        DateTimeOffset opened = DateTimeOffset.FromUnixTimeMilliseconds(openedUnixMs);
        TimeSpan elapsed = DateTimeOffset.UtcNow - opened;
        if (elapsed < MinimumFillTime)
        {
            reason = "too-fast";
            return true;
        }

        if (elapsed > MaximumAge)
        {
            reason = "stale";
            return true;
        }

        reason = string.Empty;
        return false;
    }
}
