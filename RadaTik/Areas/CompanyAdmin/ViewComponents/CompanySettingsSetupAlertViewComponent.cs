using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RadaTik.Areas.CompanyAdmin.ViewModels;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Models.Business;
using RadaTik.Security;
using RadaTik.Services.CompanySettings;

namespace RadaTik.Areas.CompanyAdmin.ViewComponents;

/// <summary>
/// تنبيه ثابت للشركات التي لم تُكمل «تهيئة إعدادات الشركة» فقط (معالج الإطلاق اختياري).
/// </summary>
public sealed class CompanySettingsSetupAlertViewComponent : ViewComponent
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly CompanySettingsService _settings;

    public CompanySettingsSetupAlertViewComponent(
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager,
        CompanySettingsService settings)
    {
        _db = db;
        _userManager = userManager;
        _settings = settings;
    }

    public async Task<IViewComponentResult> InvokeAsync()
    {
        string? area = ViewContext.RouteData.Values["area"]?.ToString();
        if (!string.Equals(area, "CompanyAdmin", StringComparison.OrdinalIgnoreCase))
        {
            return Content(string.Empty);
        }

        if (User?.Identity?.IsAuthenticated != true
            || !User.IsInRole(RoleNames.NetworkAdministrator))
        {
            return Content(string.Empty);
        }

        ApplicationUser? user = await _userManager.GetUserAsync(HttpContext.User);
        if (user?.NetworkId is not { } _)
        {
            return Content(string.Empty);
        }

        CompanyBusinessScopeHelper.CompanyScope? scope = await CompanyBusinessScopeHelper.ResolveAsync(
            HttpContext, _db, _userManager, HttpContext.User);
        if (scope == null)
        {
            return Content(string.Empty);
        }

        if (await _settings.IsSetupCompletedAsync(scope.CompanyNetworkId))
        {
            return Content(string.Empty);
        }

        string? controller = ViewContext.RouteData.Values["controller"]?.ToString();
        string? action = ViewContext.RouteData.Values["action"]?.ToString();
        bool onSetupPage = string.Equals(controller, "CompanySettings", StringComparison.OrdinalIgnoreCase)
            && string.Equals(action, "Setup", StringComparison.OrdinalIgnoreCase);

        bool hasPending = await _db.CompanySettingsChangeRequests.AsNoTracking()
            .AnyAsync(r =>
                r.CompanyNetworkId == scope.CompanyNetworkId
                && r.Status == CompanySettingsChangeStatus.Pending);

        int pendingForMe = 0;
        if (!string.IsNullOrEmpty(user.Id))
        {
            pendingForMe = await _settings.CountPendingApprovalsForUserAsync(
                scope.CompanyNetworkId, user.Id);
        }

        if (onSetupPage && !hasPending && pendingForMe == 0)
        {
            return Content(string.Empty);
        }

        string setupUrl = Url.RouteUrl("networkManager-company-settings-setup")
            ?? "/networkManager/companySettings/setup";
        string approvalsUrl = Url.Action("ChangeRequests", "CompanySettings", new { area = "CompanyAdmin" })
            ?? "/networkManager/companySettings/ChangeRequests";

        return View(new CompanySettingsSetupAlertViewModel
        {
            Show = true,
            HasPendingPartnerApprovals = hasPending,
            PendingApprovalsForMe = pendingForMe,
            SetupUrl = setupUrl,
            ApprovalsUrl = approvalsUrl
        });
    }
}
