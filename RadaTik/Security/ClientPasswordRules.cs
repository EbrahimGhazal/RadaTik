using Microsoft.AspNetCore.Identity;

namespace RadaTik.Security;

/// <summary>
/// كلمات مرور المشتركين وMikroTik بلا تعقيد إداري.
/// الحسابات الإدارية تبقى على <see cref="StrongPasswordRules"/>.
/// </summary>
public static class ClientPasswordRules
{
    /// <summary>المشترك يحتاج كلمة مرور غير فارغة فقط.</summary>
    public const int MinimumLength = 1;

    /// <summary>
    /// حد Identity يسمح بمزامنة كلمات مرور MikroTik القصيرة لحساب بوابة المشترك.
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
        !string.IsNullOrWhiteSpace(password) && password.Length >= MinimumLength;

    /// <summary>
    /// ينسخ كلمة مرور MikroTik إلى حساب البوابة كما هي، حتى لو كانت قصيرة.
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

        error = "كلمة المرور مطلوبة.";
        return false;
    }

    public static IEnumerable<string> Validate(string? password)
    {
        if (string.IsNullOrWhiteSpace(password))
        {
            yield return "كلمة المرور مطلوبة.";
        }
    }
}
