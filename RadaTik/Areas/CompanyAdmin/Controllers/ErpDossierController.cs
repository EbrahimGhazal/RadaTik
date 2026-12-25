using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using global::RadaTik.Constants;
using global::RadaTik.Data;
using global::RadaTik.Helpers;
using global::RadaTik.Models;
using global::RadaTik.Security;
using global::RadaTik.Services;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

[Area("CompanyAdmin")]
[Authorize(Roles = RoleNames.NetworkOrSystemAdministrator)]
[Authorize(Policy = FeaturePolicyProvider.PolicyPrefix + FeatureKeys.Erp)]
public class ErpDossierController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IErpDossierService _dossierService;

    public ErpDossierController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        IErpDossierService dossierService)
    {
        _context = context;
        _userManager = userManager;
        _dossierService = dossierService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? q, CancellationToken ct)
    {
        ViewData["Title"] = "الأضابير الإلكترونية";
        CompanyBusinessScopeHelper.CompanyScope? scope = await ResolveScopeAsync();
        if (scope == null)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToAction("Index", "Network");
        }

        ViewBag.CompanyName = scope.CompanyNetworkName;
        ViewBag.Query = q;
        ViewBag.Hits = await _dossierService.SearchAsync(scope.CompanyNetworkId, q, ct);
        return View();
    }

    [HttpGet]
    public async Task<IActionResult> Employee(string? userId, int? payrollEmployeeId, CancellationToken ct)
    {
        ViewData["Title"] = "اضبارة الموظف";
        CompanyBusinessScopeHelper.CompanyScope? scope = await ResolveScopeAsync();
        if (scope == null)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToAction("Index", "Network");
        }

        if (string.IsNullOrWhiteSpace(userId) && !payrollEmployeeId.HasValue)
        {
            return RedirectToAction(nameof(Index));
        }

        if (!string.IsNullOrWhiteSpace(userId) && userId.StartsWith("p:", StringComparison.Ordinal)
            && int.TryParse(userId.AsSpan(2), out int parsedPayrollId))
        {
            payrollEmployeeId ??= parsedPayrollId;
            userId = null;
        }

        ErpEmployeeDossier? dossier = await _dossierService.GetEmployeeDossierAsync(
            scope.CompanyNetworkId,
            userId,
            payrollEmployeeId,
            ct);
        if (dossier == null)
        {
            TempData["Error"] = "تعذر العثور على اضبارة الموظف ضمن نطاق الشركة.";
            return RedirectToAction(nameof(Index));
        }

        ViewBag.CompanyName = scope.CompanyNetworkName;
        ViewData["Title"] = "اضبارة الموظف — " + dossier.DisplayName;
        return View(dossier);
    }

    [HttpGet]
    public async Task<IActionResult> Subscriber(
        int id,
        string? presence,
        DateOnly? day,
        string? month,
        DateOnly? from,
        DateOnly? to,
        CancellationToken ct)
    {
        ViewData["Title"] = "اضبارة المشترك";
        CompanyBusinessScopeHelper.CompanyScope? scope = await ResolveScopeAsync();
        if (scope == null)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToAction("Index", "Network");
        }

        if (id <= 0)
        {
            return RedirectToAction(nameof(Index));
        }

        SubscriberPresenceFilter.ResolvedWindow presenceWindow = SubscriberPresenceFilter.Resolve(
            presence,
            day,
            month,
            from,
            to);

        ErpSubscriberDossier? dossier = await _dossierService.GetSubscriberDossierAsync(
            scope.CompanyNetworkId,
            id,
            presenceWindow,
            ct);
        if (dossier == null)
        {
            TempData["Error"] = "تعذر العثور على اضبارة المشترك ضمن نطاق الشركة.";
            return RedirectToAction(nameof(Index));
        }

        ViewBag.CompanyName = scope.CompanyNetworkName;
        ViewBag.PresenceWindow = presenceWindow;
        ViewData["Title"] = "اضبارة المشترك — " + dossier.Name;
        return View(dossier);
    }

    private Task<CompanyBusinessScopeHelper.CompanyScope?> ResolveScopeAsync() =>
        CompanyBusinessScopeHelper.ResolveAsync(HttpContext, _context, _userManager, User);
}
