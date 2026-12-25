using Microsoft.AspNetCore.Identity;
using RadaTik.Models;
using RadaTik.Security;

namespace RadaTik.Helpers;

/// <summary>تلميحات شام كاش لشحن محافظ الشركة/نقطة التحصيل عبر مدير النظام.</summary>
public static class ShamCashFundingHints
{
    public static bool IsShamCashMethod(PaymentMethod? method) =>
        IsShamCashMethodName(method?.Name);

    public static bool IsShamCashMethodName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        string n = name.Trim();
        return n.Contains("شام", StringComparison.OrdinalIgnoreCase)
               && n.Contains("كاش", StringComparison.OrdinalIgnoreCase);
    }

    public static async Task<string?> ResolveSystemAdminQrPathAsync(
        UserManager<ApplicationUser> userManager,
        CancellationToken ct = default)
    {
        IList<ApplicationUser> admins =
            await userManager.GetUsersInRoleAsync(RoleNames.SystemAdministrator);
        string? qr = admins
            .Where(u => !string.IsNullOrWhiteSpace(u.ShamCashQrCodePath))
            .Select(u => u.ShamCashQrCodePath)
            .FirstOrDefault();
        return string.IsNullOrWhiteSpace(qr) ? null : qr;
    }
}
