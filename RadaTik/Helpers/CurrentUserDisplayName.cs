using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Security;

namespace RadaTik.Helpers;

/// <summary>
/// اسم العرض في الشريط العلوي: للمشترك اسمه الحقيقي، ولباقي الأدوار الاسم الكامل إن وُجد.
/// </summary>
public static class CurrentUserDisplayName
{
    public static async Task<(string DisplayName, string Initials)> ResolveAsync(
        UserManager<ApplicationUser> userManager,
        ApplicationDbContext db,
        ClaimsPrincipal principal,
        CancellationToken ct = default)
    {
        string fallback = principal.Identity?.Name?.Trim() ?? "مستخدم";
        if (principal.Identity?.IsAuthenticated != true)
        {
            return ("زائر", "ز");
        }

        ApplicationUser? user = await userManager.GetUserAsync(principal);
        if (user == null)
        {
            return (fallback, InitialsOf(fallback));
        }

        string? display = null;

        if (principal.IsInRole(RoleNames.Client) && user.ClientId.HasValue)
        {
            display = await db.Clients.AsNoTracking()
                .Where(c => c.Id == user.ClientId.Value)
                .Select(c => c.Name)
                .FirstOrDefaultAsync(ct);
        }

        if (string.IsNullOrWhiteSpace(display))
        {
            display = user.FullName;
        }

        if (string.IsNullOrWhiteSpace(display))
        {
            display = user.UserName;
        }

        if (string.IsNullOrWhiteSpace(display))
        {
            display = fallback;
        }

        display = display.Trim();
        return (display, InitialsOf(display));
    }

    private static string InitialsOf(string value)
    {
        string trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return "م";
        }

        return trimmed[0].ToString().ToUpperInvariant();
    }
}
