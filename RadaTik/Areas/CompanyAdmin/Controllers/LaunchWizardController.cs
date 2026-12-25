using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RadaTik.Areas.CompanyAdmin.ViewModels;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services;
using RadaTik.ViewModels.Onboarding;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

[Area("CompanyAdmin")]
[Authorize(Roles = RoleNames.NetworkOrSystemAdministrator)]
public sealed class LaunchWizardController(
    ApplicationDbContext context,
    UserManager<ApplicationUser> userManager,
    ICompanyLaunchWizardService launchWizard,
    ICompanyAccountingService accountingService) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        (ApplicationUser user, CompanyBusinessScopeHelper.CompanyScope scope)? resolved = await ResolveAsync(ct);
        if (resolved == null)
        {
            return await RedirectToGateAsync();
        }

        CompanyLaunchWizardViewModel? model = await launchWizard.GetAsync(
            resolved.Value.user.Id,
            resolved.Value.scope.CompanyNetworkId,
            ct);
        if (model == null)
        {
            return RedirectToRoute("networkManager-dashboard");
        }

        // إعادة فتح المعالج الاختياري يلغي الإخفاء السابق حتى يظهر الدليل مجدداً إن رغب المدير.
        if (model.IsDismissed)
        {
            ApplicationUser? tracked = await context.Users.FirstOrDefaultAsync(u => u.Id == resolved.Value.user.Id, ct);
            if (tracked?.OnboardingCompanyDismissedAt != null)
            {
                tracked.OnboardingCompanyDismissedAt = null;
                tracked.LastUpdated = DateTime.Now;
                await context.SaveChangesAsync(ct);
                model = await launchWizard.GetAsync(resolved.Value.user.Id, resolved.Value.scope.CompanyNetworkId, ct)
                    ?? model;
            }
        }

        ViewData["Title"] = model.Title;
        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Capital(CancellationToken ct)
    {
        (ApplicationUser user, CompanyBusinessScopeHelper.CompanyScope scope)? resolved = await ResolveAsync(ct);
        if (resolved == null)
        {
            return await RedirectToGateAsync();
        }

        CompanyLaunchWizardViewModel? wizard = await launchWizard.GetAsync(
            resolved.Value.user.Id, resolved.Value.scope.CompanyNetworkId, ct);
        if (wizard == null)
        {
            return RedirectToRoute("networkManager-dashboard");
        }

        if (!wizard.Steps.Any(s => s.Key == CompanyLaunchStepKeys.Settings && s.IsCompleted))
        {
            TempData["Info"] = "أكمل إعدادات الشركة والشركاء أولاً.";
            return RedirectToRoute("networkManager-company-settings-setup");
        }

        await accountingService.EnsureDefaultChartOfAccountsAsync(resolved.Value.scope.CompanyNetworkId, ct);
        bool posted = await accountingService.HasOpeningCapitalAsync(resolved.Value.scope.CompanyNetworkId, ct);

        ViewData["Title"] = "قيد رأس المال";
        ViewBag.Wizard = wizard;
        return View(new LaunchCapitalFormViewModel
        {
            CompanyName = resolved.Value.scope.CompanyNetworkName,
            AlreadyPosted = posted,
            DebitAccountCode = CompanyAccountingService.CashAccountCode,
            Currency = PricingCurrency.SYP_New
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Capital(LaunchCapitalFormViewModel model, CancellationToken ct)
    {
        (ApplicationUser user, CompanyBusinessScopeHelper.CompanyScope scope)? resolved = await ResolveAsync(ct);
        if (resolved == null)
        {
            return await RedirectToGateAsync();
        }

        CompanyLaunchWizardViewModel? wizard = await launchWizard.GetAsync(
            resolved.Value.user.Id, resolved.Value.scope.CompanyNetworkId, ct);
        ViewBag.Wizard = wizard;
        ViewData["Title"] = "قيد رأس المال";
        model.CompanyName = resolved.Value.scope.CompanyNetworkName;
        model.AlreadyPosted = await accountingService.HasOpeningCapitalAsync(resolved.Value.scope.CompanyNetworkId, ct);

        if (model.AlreadyPosted)
        {
            TempData["Success"] = "قيد رأس المال مسجّل مسبقاً.";
            return RedirectToAction(nameof(Index));
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        (bool ok, string message) = await accountingService.PostOpeningCapitalAsync(
            resolved.Value.scope.CompanyNetworkId,
            model.Amount,
            model.Currency,
            model.DebitAccountCode,
            resolved.Value.user.Id,
            ct);

        if (!ok)
        {
            ModelState.AddModelError(string.Empty, message);
            return View(model);
        }

        TempData["Success"] = message;
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Finance(CancellationToken ct)
    {
        (ApplicationUser user, CompanyBusinessScopeHelper.CompanyScope scope)? resolved = await ResolveAsync(ct);
        if (resolved == null)
        {
            return await RedirectToGateAsync();
        }

        await accountingService.EnsureDefaultChartOfAccountsAsync(resolved.Value.scope.CompanyNetworkId, ct);

        CompanyLaunchWizardViewModel? wizard = await launchWizard.GetAsync(
            resolved.Value.user.Id, resolved.Value.scope.CompanyNetworkId, ct);
        ViewBag.Wizard = wizard;
        ViewData["Title"] = "النظام المالي";

        int accounts = await context.ChartOfAccounts.AsNoTracking()
            .CountAsync(a => a.CompanyNetworkId == resolved.Value.scope.CompanyNetworkId, ct);
        ViewBag.ChartCount = accounts;
        ViewBag.CompanyName = resolved.Value.scope.CompanyNetworkName;
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> FinanceContinue(CancellationToken ct)
    {
        (ApplicationUser user, CompanyBusinessScopeHelper.CompanyScope scope)? resolved = await ResolveAsync(ct);
        if (resolved == null)
        {
            return await RedirectToGateAsync();
        }

        await accountingService.EnsureDefaultChartOfAccountsAsync(resolved.Value.scope.CompanyNetworkId, ct);
        await launchWizard.AcknowledgeFinanceAsync(resolved.Value.scope.CompanyNetworkId, ct);
        TempData["Success"] = "تم تأكيد دليل الحسابات. يمكنك متابعة التهيئة.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Skip(string key, CancellationToken ct)
    {
        (ApplicationUser user, CompanyBusinessScopeHelper.CompanyScope scope)? resolved = await ResolveAsync(ct);
        if (resolved == null)
        {
            return await RedirectToGateAsync();
        }

        bool ok = await launchWizard.SkipStepAsync(resolved.Value.scope.CompanyNetworkId, key, ct);
        TempData[ok ? "Success" : "Error"] = ok
            ? "تم تخطي الخطوة. يمكنك العودة إليها لاحقاً من القائمة."
            : "لا يمكن تخطي هذه الخطوة.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Dismiss(CancellationToken ct)
    {
        ApplicationUser? user = await userManager.GetUserAsync(User);
        if (user == null)
        {
            return Challenge();
        }

        await launchWizard.DismissAsync(user.Id, ct);
        TempData["Success"] = "تم إخفاء معالج التهيئة. يمكنك فتحه لاحقاً من القائمة الجانبية متى شئت.";
        return RedirectToRoute("networkManager-dashboard");
    }

    private async Task<(ApplicationUser user, CompanyBusinessScopeHelper.CompanyScope scope)?> ResolveAsync(
        CancellationToken ct)
    {
        ApplicationUser? user = await userManager.GetUserAsync(User);
        if (user == null || !user.NetworkId.HasValue)
        {
            return null;
        }

        CompanyBusinessScopeHelper.CompanyScope? scope = await CompanyBusinessScopeHelper.ResolveAsync(
            HttpContext, context, userManager, User);
        if (scope == null)
        {
            return null;
        }

        return (user, scope);
    }

    private async Task<IActionResult> RedirectToGateAsync()
    {
        ApplicationUser? user = await userManager.GetUserAsync(User);
        if (user == null)
        {
            return Challenge();
        }

        if (user.MustChangePassword)
        {
            return RedirectToRoute("networkManager-setup-requiredPassword");
        }

        if (!user.NetworkId.HasValue)
        {
            return RedirectToAction("Create", "Network", new { area = "CompanyAdmin" });
        }

        return RedirectToRoute("networkManager-dashboard");
    }
}
