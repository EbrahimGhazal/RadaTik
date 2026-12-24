using RadaTik.Models;

namespace RadaTik.Security;

/// <summary>
/// حسابات المشترك تبقى بلا تعقيد. الحسابات الإدارية تتطلب <see cref="StrongPasswordRules"/>.
/// </summary>
public static class AccountPasswordPolicy
{
    public static IReadOnlyList<string> Validate(ApplicationUser user, string? password)
    {
        if (user.ClientId.HasValue)
        {
            return ClientPasswordRules.Validate(password).ToList();
        }

        return StrongPasswordRules.Validate(password ?? string.Empty, user.UserName, user.Email).ToList();
    }
}
