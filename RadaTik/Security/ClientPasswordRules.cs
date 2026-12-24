using Microsoft.AspNetCore.Identity;

namespace RadaTik.Security;

/// <summary>
/// معايير كلمة مرور دخول البوابة.
/// سر PPPoE على MikroTik قد يبقى قصيراً، أما كلمة مرور الحساب فلا تقل عن 8.
/// </summary>
public static class ClientPasswordRules
{
    /// <summary>الحد الأدنى لكلمة مرور دخول البوابة وIdentity.</summary>
    public const int MinimumLength = 8;

    /// <summary>
    /// حد Identity عند الإنشاء وإعادة التعيين.
    /// كلمات MikroTik الأقصر تبقى سر الراوتر ولا تُنسخ إلى حساب الدخول.
    /// </summary>
    public const int IdentitySyncMinimumLength = MinimumLength;

    public static void ConfigureIdentityOptions(PasswordOptions options)
    {
        options.RequiredLength = IdentitySyncMinimumLength;
        options.RequireDigit = false;
        options.RequireLowercase = false;
        options.RequireUppercase = false;
        options.RequireNonAlphanumeric = false;
        options.RequiredUniqueChars = 1;
    }

    public static bool MeetsMinimum(string? password) =>
        !string.IsNullOrEmpty(password) && password.Length >= MinimumLength;

    public const string ShortMikroTikPortalMessage =
        "كلمة مرور MikroTik أقصر من 8 أحرف. أدخل كلمة مرور بوابة لا تقل عن 8. سر الراوتر يبقى كما هو.";

    /// <summary>
    /// يحدد كلمة مرور حساب البوابة. السر القصير على الراوتر لا يُنسخ إلى Identity.
    /// </summary>
    public static bool TryResolvePortalPassword(
        string? dbPassword,
        string? mikroTikPassword,
        out string portalPassword,
        out string error)
    {
        portalPassword = string.IsNullOrWhiteSpace(dbPassword)
            ? mikroTikPassword ?? string.Empty
            : dbPassword.Trim();

        if (MeetsMinimum(portalPassword))
        {
            error = string.Empty;
            return true;
        }

        error = string.IsNullOrWhiteSpace(dbPassword)
            ? ShortMikroTikPortalMessage
            : Validate(portalPassword).FirstOrDefault() ?? $"كلمة المرور يجب ألا تقل عن {MinimumLength} أحرف.";
        return false;
    }

    public static IEnumerable<string> Validate(string? password)
    {
        if (string.IsNullOrWhiteSpace(password))
        {
            yield return "كلمة المرور مطلوبة.";
            yield break;
        }

        if (password.Length < MinimumLength)
        {
            yield return $"كلمة المرور يجب ألا تقل عن {MinimumLength} أحرف.";
        }
    }
}
