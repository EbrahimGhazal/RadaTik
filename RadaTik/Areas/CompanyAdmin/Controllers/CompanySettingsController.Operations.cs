using Microsoft.AspNetCore.Mvc;
using RadaTik.Areas.CompanyAdmin.ViewModels;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Models.Business;
using RadaTik.Services.Payments;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

public partial class CompanySettingsController
{
    [HttpGet]
    public async Task<IActionResult> Operations(
        [FromServices] ISmartPaySettingsService smartPay,
        CancellationToken ct)
    {
        (CompanyBusinessScopeHelper.CompanyScope? scope, IActionResult? redirect) =
            await ResolveHubScopeAsync(ct);
        if (redirect != null)
        {
            return redirect;
        }

        SmartPayCompanyOptions options = await smartPay.GetOrCreateOptionsAsync(scope!.CompanyNetworkId, ct);
        ViewData["Title"] = "التشغيل والدفع";
        ViewBag.HubActiveSection = "operations";
        return View(new CompanySettingsOperationsFormViewModel
        {
            CompanyName = scope.CompanyNetworkName,
            SmartPayEnabled = options.Enabled,
            SmartPayAllocationPolicy = options.AllocationPolicy,
            SmartIntentTtlMinutes = options.IntentTtlMinutes,
            OverdueRenewalPolicy = options.OverdueRenewalPolicy,
            UnifiedSubscriptionEndDayEnabled = options.UnifiedSubscriptionEndDayEnabled,
            UnifiedSubscriptionEndDay = options.UnifiedSubscriptionEndDay,
            UnifiedSubscriptionEndHour = options.UnifiedSubscriptionEndHour ?? 23,
            UnifiedSubscriptionEndMinute = options.UnifiedSubscriptionEndMinute ?? 59
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Operations(
        CompanySettingsOperationsFormViewModel model,
        [FromServices] ISmartPaySettingsService smartPay,
        CancellationToken ct)
    {
        (CompanyBusinessScopeHelper.CompanyScope? scope, IActionResult? redirect) =
            await ResolveHubScopeAsync(ct);
        if (redirect != null)
        {
            return redirect;
        }

        if (model.UnifiedSubscriptionEndDayEnabled
            && (model.UnifiedSubscriptionEndDay is null or < 1 or > 31))
        {
            ModelState.AddModelError(
                nameof(model.UnifiedSubscriptionEndDay),
                "أدخل رقم يوم بين 1 و 31 عند تفعيل توحيد يوم الانتهاء.");
        }

        if (model.UnifiedSubscriptionEndDayEnabled
            && model.UnifiedSubscriptionEndHour is < 0 or > 23)
        {
            ModelState.AddModelError(
                nameof(model.UnifiedSubscriptionEndHour),
                "أدخل ساعة بين 0 و 23.");
        }

        if (model.UnifiedSubscriptionEndDayEnabled
            && model.UnifiedSubscriptionEndMinute is < 0 or > 59)
        {
            ModelState.AddModelError(
                nameof(model.UnifiedSubscriptionEndMinute),
                "أدخل دقيقة بين 0 و 59.");
        }

        if (!ModelState.IsValid)
        {
            ViewData["Title"] = "التشغيل والدفع";
            ViewBag.HubActiveSection = "operations";
            model.CompanyName = scope!.CompanyNetworkName;
            return View(model);
        }

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        try
        {
            await smartPay.SaveOptionsAsync(
                scope!.CompanyNetworkId,
                model.SmartPayEnabled,
                model.SmartPayAllocationPolicy,
                model.SmartIntentTtlMinutes,
                model.OverdueRenewalPolicy,
                user?.Id,
                model.UnifiedSubscriptionEndDayEnabled,
                model.UnifiedSubscriptionEndDay,
                model.UnifiedSubscriptionEndHour,
                model.UnifiedSubscriptionEndMinute,
                ct);

            TempData["Success"] = "تم حفظ تفضيلات التشغيل والدفع.";
            return RedirectToAction(nameof(Operations));
        }
        catch (InvalidOperationException ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            ViewData["Title"] = "التشغيل والدفع";
            ViewBag.HubActiveSection = "operations";
            model.CompanyName = scope!.CompanyNetworkName;
            return View(model);
        }
    }
}
