using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using global::RadaTik.Constants;
using global::RadaTik.Data;
using global::RadaTik.Helpers;
using global::RadaTik.Models;
using global::RadaTik.Security;
using global::RadaTik.Models.Business;
using global::RadaTik.Services;
using global::RadaTik.Services.PricingPreview;
using global::RadaTik.ViewModels.Admin;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

/// <summary>
/// إدارة مستخدمي الشبكة (مدير الشركة فقط) - ضمن Area منظمة: /CompanyAdmin/Admin
/// </summary>
[Area("CompanyAdmin")]
[Authorize(Roles = RoleNames.NetworkOrSystemAdministrator)]
[Authorize(Policy = FeaturePolicyProvider.PolicyPrefix + FeatureKeys.Users)]
public partial class AdminController : Controller
{
    // Views are located under: /Areas/CompanyAdmin/Views/Admin/*

    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ILogger<AdminController> _logger;
    private readonly IUsageBasedSubscriptionChargeService _usageChargeService;
    private readonly ICreatePricingPreviewService _pricingPreviewService;
    private readonly CompanyHrIntegrationService _hrIntegrationService;

    public AdminController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        ILogger<AdminController> logger,
        IUsageBasedSubscriptionChargeService usageChargeService,
        ICreatePricingPreviewService pricingPreviewService,
        CompanyHrIntegrationService hrIntegrationService)
    {
        _context = context;
        _userManager = userManager;
        _logger = logger;
        _usageChargeService = usageChargeService;
        _pricingPreviewService = pricingPreviewService;
        _hrIntegrationService = hrIntegrationService;
    }

    [HttpGet]
    public async Task<IActionResult> CreateEmployee(string? returnUrl = null)
    {
        ApplicationUser? currentUser = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, currentUser);

        if (currentUser == null || !networkId.HasValue)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToAction("Index", "Network", new { area = "CompanyAdmin" });
        }

        CreateEmployeeViewModel vm = new CreateEmployeeViewModel
        {
            ReturnUrl = returnUrl
        };

        await LoadEmployeePermissionMatrixAsync(networkId.Value);
        await LoadEmployeeCopySourcesAsync(networkId.Value);
        await LoadEmployeeCreatePricingNoteAsync(networkId.Value);
        ViewBag.EmployeePasswordMinLength = StrongPasswordRules.MinimumLength;
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ValidateCreateEmployeeAccount(CreateEmployeeViewModel model)
    {
        ApplicationUser? currentUser = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, currentUser);
        if (currentUser == null || !networkId.HasValue)
        {
            return Json(new { isValid = false, fieldErrors = new Dictionary<string, string[]>(), generalErrors = new[] { AppMessages.SelectNetworkFirst } });
        }

        CreateEmployeeAccountValidationResult validation = await CreateEmployeeAccountValidator.ValidateAsync(_userManager, model);
        return Json(ToAccountValidationJson(validation));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateEmployee(CreateEmployeeViewModel model)
    {
        ApplicationUser? currentUser = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, currentUser);

        if (currentUser == null || !networkId.HasValue)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToAction("Index", "Network", new { area = "CompanyAdmin" });
        }

        CreateEmployeeAccountValidationResult accountValidation = await CreateEmployeeAccountValidator.ValidateAsync(_userManager, model);
        ApplyAccountValidationToModelState(accountValidation);

        if (!ValidateEmployeeDepartmentSelection(model.Department, model.SelectedPermissionIds, nameof(model.Department)))
        {
            await ReloadCreateEmployeeViewAsync(networkId.Value, wizardStep: 2);
            return View(model);
        }

        if (!ModelState.IsValid)
        {
            await ReloadCreateEmployeeViewAsync(networkId.Value, wizardStep: ResolveWizardStepFromModelState());
            return View(model);
        }

        Network? selectedNetwork = await _context.Networks
            .AsNoTracking()
            .FirstOrDefaultAsync(n => n.Id == networkId.Value);
        int companyNetworkId = selectedNetwork?.ParentNetworkId ?? networkId.Value;

        UsageImportChargeEstimate employeeChargeEstimate = await _usageChargeService.EstimateImportChargeAsync(
            companyNetworkId,
            PricingChargeUnit.PerUser,
            1);
        if (employeeChargeEstimate.HasCharge && !employeeChargeEstimate.HasSufficientBalance)
        {
            TempData["Error"] =
                $"لا يمكن إنشاء الموظف الآن: الرصيد الحالي ({employeeChargeEstimate.WalletBalance:N2}) أقل من المطلوب ({employeeChargeEstimate.RequiredAmountSyp:N2}) ل.س.ج.";
            await ReloadCreateEmployeeViewAsync(networkId.Value, wizardStep: 4);
            return View(model);
        }

        string userName = (model.UserName ?? string.Empty).Trim();
        string email = (model.Email ?? string.Empty).Trim();

        ApplicationUser user = new ApplicationUser
        {
            UserName = userName,
            Email = email,
            FullName = string.IsNullOrWhiteSpace(model.FullName) ? null : model.FullName.Trim(),
            PhoneNumber = string.IsNullOrWhiteSpace(model.PhoneNumber) ? null : model.PhoneNumber.Trim(),
            CreatedDate = DateTime.Now,
            IsActive = model.IsActive,
            NetworkId = networkId.Value,
            EmployeeDepartment = await ResolveEmployeeDepartmentForSaveAsync(
                model.Department,
                model.SelectedPermissionIds,
                networkId.Value)
        };

        IdentityResult createResult = await _userManager.CreateAsync(user, model.Password ?? string.Empty);
        if (!createResult.Succeeded)
        {
            foreach (IdentityError error in createResult.Errors)
            {
                MapIdentityErrorToModelState(error);
            }

            await ReloadCreateEmployeeViewAsync(networkId.Value, wizardStep: ResolveWizardStepFromModelState());
            return View(model);
        }

        // الموظف التابع للشركة: CompanyEmployee
        IdentityResult addRoleResult = await _userManager.AddToRoleAsync(user, RoleNames.CompanyEmployee);
        if (!addRoleResult.Succeeded)
        {
            // Rollback: لا نترك مستخدم بدون دور
            try { await _userManager.DeleteAsync(user); } catch { /* ignore */ }

            foreach (IdentityError error in addRoleResult.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Description);
            }

            await ReloadCreateEmployeeViewAsync(networkId.Value, wizardStep: 4);
            return View(model);
        }

        // حفظ الصلاحيات المختارة (Permissions) للموظف
        try
        {
            List<int> selectedIds = (model.SelectedPermissionIds ?? [])
                .Distinct()
                .ToList();

            if (selectedIds.Count > 0)
            {
                List<int> validIds = await GetAllowedPermissionIdsAsync(networkId.Value, selectedIds);

                if (validIds.Count > 0)
                {
                    _context.UserPermissions.AddRange(validIds.Select(pid => new UserPermission
                    {
                        UserId = user.Id,
                        PermissionId = pid,
                        CreatedAt = DateTime.Now
                    }));

                    await _context.SaveChangesAsync();
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "تعذر حفظ صلاحيات الموظف");
            TempData["Error"] = "تم إنشاء الموظف لكن تعذر حفظ الصلاحيات. تأكد من تطبيق الهجرات (migrations).";
        }

        try
        {
            await _hrIntegrationService.EnsurePayrollRecordForUserAsync(
                user,
                companyNetworkId,
                model.SyncToPayroll ? model.MonthlySalary : null,
                model.SyncToPayroll ? model.PayrollEmploymentType : PayrollEmploymentType.FullTime,
                model.SyncToPayroll ? model.WeeklyWorkHours : null,
                model.SyncToPayroll ? model.PayrollJobTitle : null);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "تعذر ربط الموظف بسجل الرواتب");
            TempData["Info"] = "تم إنشاء الموظف لكن تعذر إنشاء سجل الرواتب تلقائياً — أضفه يدوياً من شاشة الرواتب.";
        }

        TempData["Success"] = AppMessages.OperationSuccess;

        await _usageChargeService.ChargeUsageIncreaseAsync(companyNetworkId, currentUser.Id, PricingChargeUnit.PerUser);

        if (!string.IsNullOrWhiteSpace(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
        {
            return Redirect(model.ReturnUrl);
        }

        return RedirectToAction("Index", new { type = "employees" });
    }

    [HttpGet]
    public async Task<IActionResult> DetailsEmployee(string id, string? returnUrl = null)
    {
        ApplicationUser? currentUser = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, currentUser);

        if (currentUser == null || !networkId.HasValue)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToAction("Index", "Network", new { area = "CompanyAdmin" });
        }

        if (string.IsNullOrWhiteSpace(id))
        {
            return NotFound();
        }

        ApplicationUser? user = await _userManager.Users.FirstOrDefaultAsync(u => u.Id == id && u.NetworkId == networkId.Value);
        if (user == null)
        {
            return NotFound();
        }

        // تفاصيل الموظف/المستخدم ضمن الشبكة الحالية
        IList<string> roles = await _userManager.GetRolesAsync(user);
        DeleteEmployeeViewModel vm = new DeleteEmployeeViewModel
        {
            Id = user.Id,
            UserName = user.UserName ?? "",
            FullName = user.FullName,
            Email = user.Email,
            PhoneNumber = user.PhoneNumber,
            IsActive = user.IsActive,
            ReturnUrl = returnUrl
        };

        Network? selectedNetwork = await _context.Networks
            .AsNoTracking()
            .FirstOrDefaultAsync(n => n.Id == networkId.Value);
        int companyNetworkId = selectedNetwork?.ParentNetworkId ?? networkId.Value;
        PayrollEmployee? payroll = await _hrIntegrationService.GetPayrollForUserAsync(companyNetworkId, user.Id);
        ViewBag.Roles = roles;
        ViewBag.PayrollEmployeeId = payroll?.Id;
        ViewBag.HasPayrollRecord = payroll != null;
        ViewBag.EmployeeDepartmentName = EmployeeDepartmentTemplates.GetDisplayName(user.EmployeeDepartment);
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EnsurePayrollForEmployee(string id, decimal? monthlySalary = null)
    {
        ApplicationUser? currentUser = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, currentUser);
        if (currentUser == null || !networkId.HasValue || string.IsNullOrWhiteSpace(id))
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToAction("Index", new { type = "employees" });
        }

        ApplicationUser? user = await _userManager.Users.FirstOrDefaultAsync(u => u.Id == id && u.NetworkId == networkId.Value);
        if (user == null)
        {
            return NotFound();
        }

        Network? selectedNetwork = await _context.Networks
            .AsNoTracking()
            .FirstOrDefaultAsync(n => n.Id == networkId.Value);
        int companyNetworkId = selectedNetwork?.ParentNetworkId ?? networkId.Value;

        try
        {
            await _hrIntegrationService.EnsurePayrollRecordForUserAsync(user, companyNetworkId, monthlySalary);
            TempData["Success"] = "تم إنشاء/ربط سجل الرواتب بنجاح.";
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "EnsurePayrollForEmployee failed for {UserId}", id);
            TempData["Error"] = "تعذر ربط سجل الرواتب.";
        }

        return RedirectToAction(nameof(DetailsEmployee), new { id });
    }

    [HttpGet]
    public async Task<IActionResult> EditEmployee(string id, string? returnUrl = null)
    {
        ApplicationUser? currentUser = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, currentUser);

        if (currentUser == null || !networkId.HasValue)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToAction("Index", "Network", new { area = "CompanyAdmin" });
        }

        if (string.IsNullOrWhiteSpace(id))
        {
            return NotFound();
        }

        ApplicationUser? user = await _userManager.Users.FirstOrDefaultAsync(u => u.Id == id && u.NetworkId == networkId.Value);
        if (user == null)
        {
            return NotFound();
        }

        List<int> selectedPermissionIds = new List<int>();
        try
        {
            selectedPermissionIds = await _context.UserPermissions
                .Where(up => up.UserId == user.Id)
                .Select(up => up.PermissionId)
                .ToListAsync();
        }
        catch
        {
            // ignore (migrations not applied)
        }

        EditEmployeeViewModel vm = new EditEmployeeViewModel
        {
            Id = user.Id,
            UserName = user.UserName ?? "",
            Email = user.Email ?? "",
            FullName = user.FullName,
            PhoneNumber = user.PhoneNumber,
            IsActive = user.IsActive,
            Department = user.EmployeeDepartment,
            SelectedPermissionIds = selectedPermissionIds,
            ReturnUrl = returnUrl
        };

        if (vm.Department == EmployeeDepartment.None && selectedPermissionIds.Count > 0)
        {
            try
            {
                HashSet<string> enabledFeatureKeys = await GetEnabledFeatureKeysAsync(networkId.Value);
                List<Permission> allPermissions = await _context.Permissions.AsNoTracking().ToListAsync();
                vm.Department = EmployeeDepartmentTemplates.DetectDepartment(
                    selectedPermissionIds,
                    enabledFeatureKeys,
                    allPermissions);
            }
            catch
            {
                vm.Department = EmployeeDepartment.Custom;
            }
        }

        await LoadEmployeePermissionMatrixAsync(networkId.Value);
        return View(vm);
    }
}
