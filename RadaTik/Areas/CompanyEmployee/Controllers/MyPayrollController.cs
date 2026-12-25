using Microsoft.AspNetCore.Authorization;

using Microsoft.AspNetCore.Identity;

using Microsoft.AspNetCore.Mvc;

using Microsoft.EntityFrameworkCore;

using RadaTik.Areas.CompanyAdmin.ViewModels;

using RadaTik.Areas.CompanyEmployee.ViewModels;

using global::RadaTik.Constants;

using global::RadaTik.Data;

using global::RadaTik.Helpers;

using global::RadaTik.Models;

using global::RadaTik.Models.Business;

using global::RadaTik.Security;

using global::RadaTik.Services;

namespace RadaTik.Areas.CompanyEmployee.Controllers;



/// <summary>عرض راتب الموظف ومحفظته الشخصية (مكافآت، حسميات، سلف، طلبات سحب).</summary>

[Area("CompanyEmployee")]

[Authorize(Roles = $"{RoleNames.CompanyEmployee},{RoleNames.EmployeeLegacy}")]

[Authorize(Policy = FeaturePolicyProvider.PolicyPrefix + FeatureKeys.Payroll)]

public partial class MyPayrollController : Controller
{

    private readonly ApplicationDbContext _context;

    private readonly UserManager<ApplicationUser> _userManager;

    private readonly CompanyPayrollService _payrollService;

    private readonly CompanyHrIntegrationService _hrIntegrationService;

    private readonly PayrollWithdrawalRequestService _withdrawalRequestService;

    private readonly EmployeeWalletTopUpService _walletTopUpService;

    private readonly IPermissionService _permissionService;



    public MyPayrollController(

        ApplicationDbContext context,

        UserManager<ApplicationUser> userManager,

        CompanyPayrollService payrollService,

        CompanyHrIntegrationService hrIntegrationService,

        PayrollWithdrawalRequestService withdrawalRequestService,

        EmployeeWalletTopUpService walletTopUpService,

        IPermissionService permissionService)

    {

        _context = context;

        _userManager = userManager;

        _payrollService = payrollService;

        _hrIntegrationService = hrIntegrationService;

        _withdrawalRequestService = withdrawalRequestService;

        _walletTopUpService = walletTopUpService;

        _permissionService = permissionService;

    }



    [HttpGet]

    public async Task<IActionResult> Index(int? year, int? month)

    {

        ViewData["Title"] = "راتبي ومحفظتي";

        ApplicationUser? user = await _userManager.GetUserAsync(User);

        if (user == null)

        {

            return Challenge();

        }



        PayrollEmployee? employee = await ResolveEmployeeAsync(user);

        if (employee == null)

        {

            TempData["Error"] = "لا يوجد سجل رواتب مرتبط بحسابك. تواصل مع مدير الشركة لربطك من شاشة الرواتب.";

            return RedirectToAction("Index", "Dashboard");

        }



        (int y, int m) = EmployeePayrollSelfHelper.NormalizeYearMonth(year, month);

        EmployeeMyPayrollPageViewModel vm = await BuildPageViewModelAsync(employee, user, y, m);

        return View(vm);

    }



    [HttpPost]

    [ValidateAntiForgeryToken]

    public async Task<IActionResult> SubmitWithdrawalRequest(

        decimal amount,

        string? notes,

        int? year,

        int? month)

    {

        ApplicationUser? user = await _userManager.GetUserAsync(User);

        if (user == null)

        {

            return Challenge();

        }



        PayrollEmployee? employee = await ResolveEmployeeAsync(user);

        if (employee == null)

        {

            TempData["Error"] = "لا يوجد سجل رواتب.";

            return RedirectToAction(nameof(Index));

        }



        (int y, int m) = EmployeePayrollSelfHelper.NormalizeYearMonth(year, month);

        (bool success, string message) = await _withdrawalRequestService.SubmitAsync(

            employee,

            employee.CompanyNetworkId,

            user.Id,

            y,

            m,

            amount,

            notes);



        TempData[success ? "Success" : "Error"] = message;

        return RedirectToAction(nameof(Index), new { year = y, month = m });

    }



    [HttpPost]

    [ValidateAntiForgeryToken]

    public async Task<IActionResult> CancelWithdrawalRequest(int requestId, int? year, int? month)

    {

        ApplicationUser? user = await _userManager.GetUserAsync(User);

        if (user == null)

        {

            return Challenge();

        }



        PayrollEmployee? employee = await ResolveEmployeeAsync(user);

        if (employee == null)

        {

            TempData["Error"] = "لا يوجد سجل رواتب.";

            return RedirectToAction(nameof(Index));

        }



        (bool success, string message) = await _withdrawalRequestService.CancelPendingAsync(

            requestId,

            employee.Id,

            user.Id);



        (int y, int m) = EmployeePayrollSelfHelper.NormalizeYearMonth(year, month);

        TempData[success ? "Success" : "Error"] = message;

        return RedirectToAction(nameof(Index), new { year = y, month = m });

    }



    [HttpPost]

    [ValidateAntiForgeryToken]

    public async Task<IActionResult> SubmitWalletTopUpRequest(decimal amount, string? notes)

    {

        ApplicationUser? user = await _userManager.GetUserAsync(User);

        if (user == null)

        {

            return Challenge();

        }



        if (!await _permissionService.HasPermissionAsync(User, "Payroll.WalletTopUp.Request"))

        {

            TempData["Error"] = "ليس لديك صلاحية طلب تغذية المحفظة.";

            return RedirectToAction(nameof(Index));

        }



        PayrollEmployee? employee = await ResolveEmployeeAsync(user);

        if (employee == null)

        {

            TempData["Error"] = "لا يوجد سجل رواتب.";

            return RedirectToAction(nameof(Index));

        }



        EmployeePayrollSelfHelper.SelfPayrollContext? self =

            await EmployeePayrollSelfHelper.ResolveSelfPayrollAsync(_context, user);

        if (self == null)

        {

            TempData["Error"] = "تعذر تحديد الشركة.";

            return RedirectToAction(nameof(Index));

        }



        EmployeeWalletTopUpOutcome outcome = await _walletTopUpService.SubmitRequestAsync(

            employee,

            self.CompanyNetworkId,

            user.Id,

            amount,

            EmployeeWalletTopUpRequestSource.EmployeeSelf,

            notes);



        TempData[outcome.Success ? "Success" : "Error"] = outcome.Message;

        return RedirectToAction(nameof(Index));

    }



    [HttpPost]

    [ValidateAntiForgeryToken]

    public async Task<IActionResult> CancelWalletTopUpRequest(int requestId)

    {

        ApplicationUser? user = await _userManager.GetUserAsync(User);

        if (user == null)

        {

            return Challenge();

        }



        PayrollEmployee? employee = await ResolveEmployeeAsync(user);

        if (employee == null)

        {

            TempData["Error"] = "لا يوجد سجل رواتب.";

            return RedirectToAction(nameof(Index));

        }



        EmployeeWalletTopUpOutcome outcome = await _walletTopUpService.CancelPendingAsync(

            requestId, employee.Id, user.Id);



        TempData[outcome.Success ? "Success" : "Error"] = outcome.Message;

        return RedirectToAction(nameof(Index));

    }
}
