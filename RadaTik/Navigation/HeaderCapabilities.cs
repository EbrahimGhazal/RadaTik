using System.Security.Claims;
using RadaTik.Security;

namespace RadaTik.Navigation;

/// <summary>
/// عقد موحّد لقدرات الشريط العلوي حسب الدور والصلاحيات.
/// الشكل واحد؛ القيم تختلف.
/// </summary>
public sealed class HeaderCapabilities
{
    public bool ShowSearch { get; init; }
    public bool ShowNotifications { get; init; }
    public bool ShowSystemAdminNotificationDropdown { get; init; }
    public bool ShowWallet { get; init; }
    public bool ShowUserMenu { get; init; }
    public bool ShowThemeToggle { get; init; } = true;
    public bool ShowSidebarToggle { get; init; } = true;
    public bool ShowMobileDock { get; init; }
    public string? MobileDockPartial { get; init; }

    public static HeaderCapabilities For(
        ClaimsPrincipal user,
        string? areaName,
        bool isClientOnly,
        bool isCollectionPointOnly)
    {
        bool authenticated = user.Identity?.IsAuthenticated == true;
        bool isSystemAdmin = user.IsInRole(RoleNames.SystemAdministrator);
        bool isOpsRole = authenticated && !isClientOnly && !isCollectionPointOnly;

        bool showDock = authenticated && (
            string.Equals(areaName, "ClientPortal", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(areaName, "CollectionPoint", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(areaName, "CompanyEmployee", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(areaName, "CompanyAdmin", StringComparison.OrdinalIgnoreCase));

        return new HeaderCapabilities
        {
            // بحث تنقّل الدور: متاح لكل الأدوار المسجّلة (مدير نظام/شركة، موظف، عميل، نقطة تحصيل)
            ShowSearch = authenticated,
            ShowNotifications = isOpsRole,
            ShowSystemAdminNotificationDropdown = isOpsRole && isSystemAdmin,
            ShowWallet = authenticated,
            ShowUserMenu = authenticated,
            ShowMobileDock = showDock,
            MobileDockPartial = string.Equals(areaName, "CollectionPoint", StringComparison.OrdinalIgnoreCase)
                ? "_CollectionPointMobileDock"
                : string.Equals(areaName, "ClientPortal", StringComparison.OrdinalIgnoreCase)
                    ? "_MobileDock"
                    : string.Equals(areaName, "CompanyEmployee", StringComparison.OrdinalIgnoreCase)
                        ? "_EmployeeMobileDock"
                        : string.Equals(areaName, "CompanyAdmin", StringComparison.OrdinalIgnoreCase)
                            ? "_CompanyAdminMobileDock"
                            : null
        };
    }
}
