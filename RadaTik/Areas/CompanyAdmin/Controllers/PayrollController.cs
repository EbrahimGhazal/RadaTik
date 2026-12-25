using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RadaTik.Areas.CompanyAdmin.ViewModels;
using global::RadaTik.Constants;
using global::RadaTik.Data;
using global::RadaTik.Helpers;
using global::RadaTik.Models;
using global::RadaTik.Models.Business;
using global::RadaTik.Security;
using global::RadaTik.Services;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

[Area("CompanyAdmin")]
[Authorize(Roles = RoleNames.NetworkOrSystemAdministrator)]
[Authorize(Policy = FeaturePolicyProvider.PolicyPrefix + FeatureKeys.Payroll)]
public partial class PayrollController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly CompanyPayrollService _payrollService;
    private readonly ICompanyMoneyDiaryService _moneyDiaryService;
    private readonly CompanyHrIntegrationService _hrIntegrationService;
    private readonly PayrollWithdrawalRequestService _withdrawalRequestService;

    public PayrollController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        CompanyPayrollService payrollService,
        ICompanyMoneyDiaryService moneyDiaryService,
        CompanyHrIntegrationService hrIntegrationService,
        PayrollWithdrawalRequestService withdrawalRequestService)
    {
        _context = context;
        _userManager = userManager;
        _payrollService = payrollService;
        _moneyDiaryService = moneyDiaryService;
        _hrIntegrationService = hrIntegrationService;
        _withdrawalRequestService = withdrawalRequestService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(int? year, int? month)
    {
        ViewData["Title"] = "رواتب الموظفين";
        CompanyBusinessScopeHelper.CompanyScope? scope = await CompanyBusinessScopeHelper.ResolveAsync(
            HttpContext, _context, _userManager, User);
        if (scope == null)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToAction("Index", "Network");
        }

        (int y, int m) = NormalizeYearMonth(year, month);
        PayrollIndexViewModel vm = await LoadMonthViewModelAsync(scope.CompanyNetworkId, y, m);

        ViewBag.CompanyName = scope.CompanyNetworkName;
        ViewBag.BusinessModuleTitle = "رواتب الموظفين";
        ViewBag.BusinessModuleHint =
            "إدارة الدوام، السحوبات، السلف، المكافآت، الحسومات، وزيادات الراتب. الصرف النهائي = الراتب + المكافآت − الحسومات − السحوبات − السلف.";
        ViewBag.PendingWithdrawalRequests = await _context.PayrollWithdrawalRequests
            .AsNoTracking()
            .Include(r => r.PayrollEmployee)
            .Where(r =>
                r.CompanyNetworkId == scope.CompanyNetworkId
                && r.Status == PayrollWithdrawalRequestStatus.Pending)
            .OrderByDescending(r => r.CreatedAt)
            .Take(30)
            .ToListAsync();

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReviewWithdrawalRequest(
        int id,
        bool approve,
        string? reviewNotes,
        int? year,
        int? month)
    {
        CompanyBusinessScopeHelper.CompanyScope? scope = await CompanyBusinessScopeHelper.ResolveAsync(
            HttpContext, _context, _userManager, User);
        if (scope == null)
        {
            return RedirectToAction(nameof(Index));
        }

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        (bool success, string message) = await _withdrawalRequestService.ReviewAsync(
            id,
            scope.CompanyNetworkId,
            user?.Id ?? "",
            approve,
            reviewNotes);

        TempData[success ? "Success" : "Error"] = message;
        return RedirectToAction(nameof(Index), new { year, month });
    }

    [HttpGet]
    public async Task<IActionResult> Print(int? year, int? month)
    {
        CompanyBusinessScopeHelper.CompanyScope? scope = await CompanyBusinessScopeHelper.ResolveAsync(
            HttpContext, _context, _userManager, User);
        if (scope == null)
        {
            return RedirectToAction("Index", "Network");
        }

        (int y, int m) = NormalizeYearMonth(year, month);
        PayrollIndexViewModel vm = await LoadMonthViewModelAsync(scope.CompanyNetworkId, y, m);
        ViewBag.CompanyName = scope.CompanyNetworkName;
        ViewBag.PrintTitle = "كشف رواتب الموظفين";
        await PrintStampSignatureHelper.ApplyToViewBagAsync(this, _context, scope.CompanyNetworkId);
        return View("Print", vm);
    }

    [HttpGet]
    public async Task<IActionResult> ExportExcel(int? year, int? month)
    {
        CompanyBusinessScopeHelper.CompanyScope? scope = await CompanyBusinessScopeHelper.ResolveAsync(
            HttpContext, _context, _userManager, User);
        if (scope == null)
        {
            return RedirectToAction(nameof(Index));
        }

        (int y, int m) = NormalizeYearMonth(year, month);
        PayrollIndexViewModel vm = await LoadMonthViewModelAsync(scope.CompanyNetworkId, y, m);
        string fileName = CompanyBusinessExcelHelper.SanitizeFileName($"رواتب_{scope.CompanyNetworkName}_{y}_{m:D2}.xlsx");

        byte[] bytes = CompanyBusinessExcelHelper.BuildWorkbook(ws =>
        {
            ws.Cell(1, 1).Value = $"رواتب — {scope.CompanyNetworkName} — {y}/{m}";
            ws.Cell(2, 1).Value = $"صافي مستحق: {vm.TotalNetPayable:N2} | مُصروف: {vm.TotalPaid:N2} | معلّق: {vm.TotalPending:N2}";
            int row = 4;
            ws.Cell(row, 1).Value = "الموظف";
            ws.Cell(row, 2).Value = "أساسي";
            ws.Cell(row, 3).Value = "مكافآت";
            ws.Cell(row, 4).Value = "حسومات";
            ws.Cell(row, 5).Value = "سحوبات";
            ws.Cell(row, 6).Value = "سلف";
            ws.Cell(row, 7).Value = "المستحق";
            ws.Cell(row, 8).Value = "الحالة";
            ws.Row(row).Style.Font.Bold = true;
            row++;
            foreach (PayrollPaymentRowViewModel r in vm.Rows)
            {
                ws.Cell(row, 1).Value = r.EmployeeName;
                ws.Cell(row, 2).Value = r.BaseAmount;
                ws.Cell(row, 3).Value = r.Bonus + r.TransactionBonus;
                ws.Cell(row, 4).Value = r.Deduction + r.TransactionDeduction;
                ws.Cell(row, 5).Value = r.Withdrawals;
                ws.Cell(row, 6).Value = r.Advances;
                ws.Cell(row, 7).Value = r.NetPayable;
                ws.Cell(row, 8).Value = r.IsPaid ? "مُصروف" : "معلق";
                row++;
            }
        });

        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
    }

    [HttpGet]
    public async Task<IActionResult> Employees()
    {
        ViewData["Title"] = "إدارة موظفي الشركة";
        CompanyBusinessScopeHelper.CompanyScope? scope = await CompanyBusinessScopeHelper.ResolveAsync(
            HttpContext, _context, _userManager, User);
        if (scope == null)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToAction("Index", "Network");
        }

        ViewBag.CompanyName = scope.CompanyNetworkName;
        List<PayrollSystemUserOptionViewModel> linkableUsers =
            await LoadLinkableSystemUsersAsync(scope.CompanyNetworkId, null);
        ViewBag.LinkableUsers = linkableUsers;
        ViewBag.UnlinkedSystemEmployeeCount = linkableUsers.Count;

        List<PayrollEmployee> employees = await _context.PayrollEmployees
            .AsNoTracking()
            .Include(e => e.ApplicationUser)
            .Where(e => e.CompanyNetworkId == scope.CompanyNetworkId)
            .OrderBy(e => e.FullName)
            .ToListAsync();

        return View(employees);
    }

    [HttpGet]
    public async Task<IActionResult> EmployeeDetails(int id, int? year, int? month)
    {
        CompanyBusinessScopeHelper.CompanyScope? scope = await CompanyBusinessScopeHelper.ResolveAsync(
            HttpContext, _context, _userManager, User);
        if (scope == null)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToAction(nameof(Employees));
        }

        PayrollEmployee? employee = await _context.PayrollEmployees
            .Include(e => e.ApplicationUser)
            .FirstOrDefaultAsync(e => e.Id == id && e.CompanyNetworkId == scope.CompanyNetworkId);
        if (employee == null)
        {
            return NotFound();
        }

        (int y, int m) = NormalizeYearMonth(year, month);
        ViewData["Title"] = $"ملف الموظف — {employee.FullName}";

        PayrollPayment? payment = await _context.PayrollPayments
            .FirstOrDefaultAsync(p =>
                p.PayrollEmployeeId == employee.Id && p.Year == y && p.Month == m);

        PayrollMonthLedger ledger = await _payrollService.BuildMonthLedgerAsync(employee, y, m, payment);

        List<PayrollTransaction> transactions = await _context.PayrollTransactions
            .AsNoTracking()
            .Where(t => t.PayrollEmployeeId == employee.Id && t.Year == y && t.Month == m)
            .OrderByDescending(t => t.TransactionDate)
            .ToListAsync();

        List<PayrollSalaryRevision> revisions = await _context.PayrollSalaryRevisions
            .AsNoTracking()
            .Where(r => r.PayrollEmployeeId == employee.Id)
            .OrderByDescending(r => r.EffectiveDate)
            .Take(20)
            .ToListAsync();

        PayrollEmployeeDetailsViewModel vm = new()
        {
            EmployeeId = employee.Id,
            FullName = employee.FullName,
            JobTitle = employee.JobTitle,
            Phone = employee.Phone,
            EmploymentType = employee.EmploymentType,
            EmploymentLabel = CompanyPayrollService.EmploymentTypeLabel(employee.EmploymentType),
            WeeklyWorkHours = employee.WeeklyWorkHours,
            MonthlySalary = employee.MonthlySalary,
            HireDate = employee.HireDate,
            IsActive = employee.IsActive,
            LinkedUserName = employee.ApplicationUser?.UserName,
            LinkedApplicationUserId = employee.ApplicationUserId,
            Year = y,
            Month = m,
            MonthPayment = payment,
            MonthSummary = MapLedgerSummary(ledger),
            Transactions = transactions.Select(t => new PayrollTransactionRowViewModel
            {
                Id = t.Id,
                Type = t.Type,
                TypeLabel = CompanyPayrollService.TransactionTypeLabel(t.Type),
                Amount = t.Amount,
                TransactionDate = t.TransactionDate,
                Notes = t.Notes
            }).ToList(),
            SalaryRevisions = revisions.Select(r => new PayrollSalaryRevisionRowViewModel
            {
                EffectiveDate = r.EffectiveDate,
                PreviousSalary = r.PreviousSalary,
                NewSalary = r.NewSalary,
                AdjustmentDescription = FormatRevisionDescription(r),
                Notes = r.Notes
            }).ToList()
        };

        ViewBag.CompanyName = scope.CompanyNetworkName;
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SyncSystemEmployees()
    {
        CompanyBusinessScopeHelper.CompanyScope? scope = await CompanyBusinessScopeHelper.ResolveAsync(
            HttpContext, _context, _userManager, User);
        if (scope == null)
        {
            return RedirectToAction(nameof(Employees));
        }

        int created = await _hrIntegrationService.SyncUnlinkedSystemEmployeesAsync(
            scope.CompanyNetworkId,
            _userManager);
        TempData["Success"] = created > 0
            ? $"تم إنشاء {created} سجل رواتب مرتبطاً بحسابات النظام."
            : "لا يوجد موظفو نظام غير مربوطين — كل شيء محدّث.";
        return RedirectToAction(nameof(Employees));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateEmployee(
        string fullName,
        string? jobTitle,
        string? phone,
        decimal monthlySalary,
        PayrollEmploymentType employmentType,
        decimal weeklyWorkHours,
        DateTime? hireDate,
        string? applicationUserId)
    {
        CompanyBusinessScopeHelper.CompanyScope? scope = await CompanyBusinessScopeHelper.ResolveAsync(
            HttpContext, _context, _userManager, User);
        if (scope == null)
        {
            return RedirectToAction(nameof(Employees));
        }

        fullName = (fullName ?? "").Trim();
        if (string.IsNullOrWhiteSpace(fullName))
        {
            TempData["Error"] = "اسم الموظف مطلوب.";
            return RedirectToAction(nameof(Employees));
        }

        if (monthlySalary < 0m)
        {
            TempData["Error"] = "الراتب لا يمكن أن يكون سالباً.";
            return RedirectToAction(nameof(Employees));
        }

        if (!await ValidateUserLinkAsync(scope.CompanyNetworkId, applicationUserId, null))
        {
            return RedirectToAction(nameof(Employees));
        }

        _context.PayrollEmployees.Add(new PayrollEmployee
        {
            CompanyNetworkId = scope.CompanyNetworkId,
            FullName = fullName,
            JobTitle = string.IsNullOrWhiteSpace(jobTitle) ? null : jobTitle.Trim(),
            Phone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim(),
            MonthlySalary = monthlySalary,
            EmploymentType = employmentType,
            WeeklyWorkHours = NormalizeWeeklyHours(employmentType, weeklyWorkHours),
            HireDate = hireDate?.Date,
            ApplicationUserId = string.IsNullOrWhiteSpace(applicationUserId) ? null : applicationUserId
        });
        await _context.SaveChangesAsync();
        TempData["Success"] = "تمت إضافة الموظف.";
        return RedirectToAction(nameof(Employees));
    }
}
