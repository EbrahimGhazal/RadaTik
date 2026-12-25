using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using RadaTik.Models;
using RadaTik.Security;

namespace RadaTik.Services.Auth;

public interface IPasswordResetIdentityResolver
{
    /// <summary>
    /// يحل حساب الاستعادة من اسم مستخدم / بريد / جوال، مع تفضيل أدوار التشغيل
    /// (نقطة تحصيل، مدير شركة، موظف) على حسابات المشتركين عند تطابق الهاتف.
    /// </summary>
    Task<ApplicationUser?> ResolveAsync(string? lookup, CancellationToken cancellationToken = default);
}

/// <summary>
/// حل هوية مخصص لاستعادة كلمة المرور — لا يعتمد على مسار دخول المشتركين فقط.
/// </summary>
public sealed class PasswordResetIdentityResolver(
    UserManager<ApplicationUser> userManager,
    ILoginIdentityResolver loginIdentityResolver) : IPasswordResetIdentityResolver
{
    public async Task<ApplicationUser?> ResolveAsync(
        string? lookup,
        CancellationToken cancellationToken = default)
    {
        string input = (lookup ?? string.Empty).Trim();
        if (input.Length == 0)
        {
            return null;
        }

        ApplicationUser? byName = await userManager.FindByNameAsync(input);
        if (byName != null)
        {
            return byName;
        }

        ApplicationUser? byEmail = await userManager.FindByEmailAsync(input);
        if (byEmail != null)
        {
            return byEmail;
        }

        string digits = LoginIdentityResolver.DigitsOnly(input);
        if (digits.Length >= 8)
        {
            ApplicationUser? byStaffPhone = await FindBestStaffUserByPhoneAsync(digits, cancellationToken);
            if (byStaffPhone != null)
            {
                return byStaffPhone;
            }
        }

        // توافق: قد يكون الإدخال اسم مستخدم MikroTik لمشترك مرتبط ببوابة.
        return await loginIdentityResolver.ResolveAsync(input, cancellationToken);
    }

    private async Task<ApplicationUser?> FindBestStaffUserByPhoneAsync(
        string digits,
        CancellationToken cancellationToken)
    {
        string[] tokens = LoginIdentityResolver.PhoneSearchTokens(digits);
        string t0 = tokens[0];
        string t1 = tokens.Length > 1 ? tokens[1] : t0;
        string t2 = tokens.Length > 2 ? tokens[2] : t0;
        string t3 = tokens.Length > 3 ? tokens[3] : t0;

        List<ApplicationUser> candidates = await userManager.Users
            .Where(u => u.PhoneNumber != null
                        && u.PhoneNumber != ""
                        && (u.PhoneNumber.Contains(t0)
                            || u.PhoneNumber.Contains(t1)
                            || u.PhoneNumber.Contains(t2)
                            || u.PhoneNumber.Contains(t3)))
            .ToListAsync(cancellationToken);

        List<ApplicationUser> matched = candidates
            .Where(u => LoginIdentityResolver.PhonesMatch(
                LoginIdentityResolver.DigitsOnly(u.PhoneNumber),
                digits))
            .ToList();

        if (matched.Count == 0)
        {
            return null;
        }

        if (matched.Count == 1)
        {
            return matched[0];
        }

        ApplicationUser? best = null;
        int bestScore = int.MinValue;
        foreach (ApplicationUser user in matched)
        {
            IList<string> roles = await userManager.GetRolesAsync(user);
            int score = ScoreRoles(roles);
            if (score > bestScore)
            {
                bestScore = score;
                best = user;
            }
        }

        return best ?? matched[0];
    }

    /// <summary>
    /// أولوية أعلى لجهة التشغيل حتى لا يُوجَّه طلب نقطة التحصيل كمشترك بالخطأ.
    /// </summary>
    public static int ScoreRoles(IEnumerable<string> roles)
    {
        HashSet<string> set = new(
            (roles ?? Array.Empty<string>()).Where(r => !string.IsNullOrWhiteSpace(r)),
            StringComparer.OrdinalIgnoreCase);

        if (set.Contains(RoleNames.CollectionPoint))
        {
            return 100;
        }

        if (set.Contains(RoleNames.NetworkAdministrator))
        {
            return 90;
        }

        if (set.Contains(RoleNames.SystemEmployee))
        {
            return 80;
        }

        if (set.Contains(RoleNames.SystemAdministrator))
        {
            return 70;
        }

        if (set.Contains(RoleNames.CompanyEmployee) || set.Contains(RoleNames.EmployeeLegacy))
        {
            return 50;
        }

        if (set.Contains(RoleNames.Client))
        {
            return 10;
        }

        return 0;
    }
}
