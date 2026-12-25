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

public partial class PayrollController
{

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateEmployee(
        int id,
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

        PayrollEmployee? emp = await _context.PayrollEmployees
            .FirstOrDefaultAsync(e => e.Id == id && e.CompanyNetworkId == scope.CompanyNetworkId);
        if (emp == null)
        {
            TempData["Error"] = "الموظف غير موجود.";
            return RedirectToAction(nameof(Employees));
        }

        fullName = (fullName ?? "").Trim();
        if (string.IsNullOrWhiteSpace(fullName))
        {
            TempData["Error"] = "اسم الموظف مطلوب.";
            return RedirectToAction(nameof(Employees));
        }

        if (!await ValidateUserLinkAsync(scope.CompanyNetworkId, applicationUserId, emp.Id))
        {
            return RedirectToAction(nameof(Employees));
        }

        emp.FullName = fullName;
        emp.JobTitle = string.IsNullOrWhiteSpace(jobTitle) ? null : jobTitle.Trim();
        emp.Phone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();
        emp.MonthlySalary = Math.Max(0m, monthlySalary);
        emp.EmploymentType = employmentType;
        emp.WeeklyWorkHours = NormalizeWeeklyHours(employmentType, weeklyWorkHours);
        emp.HireDate = hireDate?.Date;
        emp.ApplicationUserId = string.IsNullOrWhiteSpace(applicationUserId) ? null : applicationUserId;
        await _context.SaveChangesAsync();
        TempData["Success"] = "تم تحديث بيانات الموظف.";
        return RedirectToAction(nameof(Employees));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleEmployee(int id, bool isActive)
    {
        CompanyBusinessScopeHelper.CompanyScope? scope = await CompanyBusinessScopeHelper.ResolveAsync(
            HttpContext, _context, _userManager, User);
        if (scope == null)
        {
            return RedirectToAction(nameof(Employees));
        }

        PayrollEmployee? emp = await _context.PayrollEmployees
            .FirstOrDefaultAsync(e => e.Id == id && e.CompanyNetworkId == scope.CompanyNetworkId);
        if (emp == null)
        {
            TempData["Error"] = "الموظف غير موجود.";
            return RedirectToAction(nameof(Employees));
        }

        emp.IsActive = isActive;
        if (!isActive)
        {
            emp.TerminationDate ??= DateTime.UtcNow.Date;
        }
        else
        {
            emp.TerminationDate = null;
        }

        await _context.SaveChangesAsync();
        TempData["Success"] = isActive ? "تم تفعيل الموظف." : "تم إيقاف الموظف.";
        return RedirectToAction(nameof(Employees));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddTransaction(
        int employeeId,
        PayrollTransactionType type,
        decimal amount,
        int year,
        int month,
        string? notes,
        DateTime? transactionDate)
    {
        CompanyBusinessScopeHelper.CompanyScope? scope = await CompanyBusinessScopeHelper.ResolveAsync(
            HttpContext, _context, _userManager, User);
        if (scope == null)
        {
            return RedirectToAction(nameof(EmployeeDetails), new { id = employeeId, year, month });
        }

        if (amount <= 0m)
        {
            TempData["Error"] = "المبلغ يجب أن يكون أكبر من صفر.";
            return RedirectToAction(nameof(EmployeeDetails), new { id = employeeId, year, month });
        }

        PayrollEmployee? employee = await _context.PayrollEmployees
            .FirstOrDefaultAsync(e => e.Id == employeeId && e.CompanyNetworkId == scope.CompanyNetworkId);
        if (employee == null)
        {
            TempData["Error"] = "الموظف غير موجود.";
            return RedirectToAction(nameof(Employees));
        }

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        _context.PayrollTransactions.Add(new PayrollTransaction
        {
            CompanyNetworkId = scope.CompanyNetworkId,
            PayrollEmployeeId = employee.Id,
            Type = type,
            Amount = amount,
            Year = year,
            Month = month,
            TransactionDate = transactionDate?.Date ?? DateTime.UtcNow,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            CreatedByUserId = user?.Id
        });
        await _context.SaveChangesAsync();

        TempData["Success"] = $"تم تسجيل {CompanyPayrollService.TransactionTypeLabel(type)}.";
        return RedirectToAction(nameof(EmployeeDetails), new { id = employeeId, year, month });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ApplySalaryIncrease(
        int employeeId,
        PayrollSalaryAdjustmentType adjustmentType,
        decimal adjustmentValue,
        string? notes,
        DateTime? effectiveDate)
    {
        CompanyBusinessScopeHelper.CompanyScope? scope = await CompanyBusinessScopeHelper.ResolveAsync(
            HttpContext, _context, _userManager, User);
        if (scope == null)
        {
            return RedirectToAction(nameof(EmployeeDetails), new { id = employeeId });
        }

        if (adjustmentValue <= 0m)
        {
            TempData["Error"] = "قيمة الزيادة يجب أن تكون أكبر من صفر.";
            return RedirectToAction(nameof(EmployeeDetails), new { id = employeeId });
        }

        PayrollEmployee? employee = await _context.PayrollEmployees
            .FirstOrDefaultAsync(e => e.Id == employeeId && e.CompanyNetworkId == scope.CompanyNetworkId);
        if (employee == null)
        {
            TempData["Error"] = "الموظف غير موجود.";
            return RedirectToAction(nameof(Employees));
        }

        decimal previous = employee.MonthlySalary;
        decimal updated = CompanyPayrollService.CalculateSalaryAfterAdjustment(
            previous, adjustmentType, adjustmentValue);

        if (updated <= previous)
        {
            TempData["Error"] = "الزيادة لا تغيّر الراتب — تحقق من القيمة.";
            return RedirectToAction(nameof(EmployeeDetails), new { id = employeeId });
        }

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        employee.MonthlySalary = updated;
        _context.PayrollSalaryRevisions.Add(new PayrollSalaryRevision
        {
            CompanyNetworkId = scope.CompanyNetworkId,
            PayrollEmployeeId = employee.Id,
            PreviousSalary = previous,
            NewSalary = updated,
            AdjustmentType = adjustmentType,
            AdjustmentValue = adjustmentValue,
            EffectiveDate = effectiveDate?.Date ?? DateTime.UtcNow,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            CreatedByUserId = user?.Id
        });
        await _context.SaveChangesAsync();

        TempData["Success"] = $"تم رفع الراتب من {previous:N0} إلى {updated:N0} ل.س.";
        return RedirectToAction(nameof(EmployeeDetails), new { id = employeeId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PrepareMonth(int year, int month)
    {
        CompanyBusinessScopeHelper.CompanyScope? scope = await CompanyBusinessScopeHelper.ResolveAsync(
            HttpContext, _context, _userManager, User);
        if (scope == null)
        {
            return RedirectToAction(nameof(Index));
        }

        List<PayrollEmployee> employees = await _context.PayrollEmployees
            .Where(e => e.CompanyNetworkId == scope.CompanyNetworkId)
            .ToListAsync();

        HashSet<int> existingEmployeeIds = (await _context.PayrollPayments
            .Where(p => p.CompanyNetworkId == scope.CompanyNetworkId && p.Year == year && p.Month == month)
            .Select(p => p.PayrollEmployeeId)
            .ToListAsync()).ToHashSet();

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int added = 0;
        foreach (PayrollEmployee emp in employees)
        {
            if (existingEmployeeIds.Contains(emp.Id)
                || !CompanyPayrollService.WasEmployedInMonth(emp, year, month))
            {
                continue;
            }

            _context.PayrollPayments.Add(new PayrollPayment
            {
                CompanyNetworkId = scope.CompanyNetworkId,
                PayrollEmployeeId = emp.Id,
                Year = year,
                Month = month,
                BaseAmount = CompanyPayrollService.CalculateProratedMonthlyBase(emp, year, month),
                CreatedByUserId = user?.Id
            });
            added++;
        }

        await _context.SaveChangesAsync();
        TempData["Success"] = added > 0
            ? $"تم تجهيز {added} سجل راتب للشهر."
            : "كل الموظفين النشطين لديهم سجل لهذا الشهر.";
        return RedirectToAction(nameof(Index), new { year, month });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdatePayment(
        int id,
        decimal baseAmount,
        decimal bonus,
        decimal deduction,
        string? notes,
        int year,
        int month)
    {
        CompanyBusinessScopeHelper.CompanyScope? scope = await CompanyBusinessScopeHelper.ResolveAsync(
            HttpContext, _context, _userManager, User);
        if (scope == null)
        {
            return RedirectToAction(nameof(Index), new { year, month });
        }

        PayrollPayment? payment = await _context.PayrollPayments
            .FirstOrDefaultAsync(p => p.Id == id && p.CompanyNetworkId == scope.CompanyNetworkId);
        if (payment == null)
        {
            TempData["Error"] = "السجل غير موجود.";
            return RedirectToAction(nameof(Index), new { year, month });
        }

        if (payment.IsPaid)
        {
            TempData["Error"] = "لا يمكن تعديل راتب مُصروف مسبقاً.";
            return RedirectToAction(nameof(Index), new { year, month });
        }

        payment.BaseAmount = Math.Max(0m, baseAmount);
        payment.Bonus = Math.Max(0m, bonus);
        payment.Deduction = Math.Max(0m, deduction);
        payment.Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        await _context.SaveChangesAsync();
        TempData["Success"] = "تم حفظ التعديل.";
        return RedirectToAction(nameof(Index), new { year, month });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkPaid(int id, int year, int month, bool postToMoneyDiary = false)
    {
        CompanyBusinessScopeHelper.CompanyScope? scope = await CompanyBusinessScopeHelper.ResolveAsync(
            HttpContext, _context, _userManager, User);
        if (scope == null)
        {
            return RedirectToAction(nameof(Index), new { year, month });
        }

        PayrollPayment? payment = await _context.PayrollPayments
            .Include(p => p.PayrollEmployee)
            .FirstOrDefaultAsync(p => p.Id == id && p.CompanyNetworkId == scope.CompanyNetworkId);
        if (payment == null || payment.PayrollEmployee == null)
        {
            TempData["Error"] = "السجل غير موجود.";
            return RedirectToAction(nameof(Index), new { year, month });
        }

        PayrollMonthLedger ledger = await _payrollService.BuildMonthLedgerAsync(
            payment.PayrollEmployee, year, month, payment);

        payment.IsPaid = true;
        payment.PaidAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();

        string employeeName = payment.PayrollEmployee.FullName;
        string diaryDescription = $"راتب {employeeName} — {month}/{year}";

        if (postToMoneyDiary && ledger.NetPayable > 0m)
        {
            ApplicationUser? actor = await _userManager.GetUserAsync(User);
            bool posted = await _moneyDiaryService.TryPostSalaryExpenseAsync(
                scope.CompanyNetworkId,
                payment.Id,
                ledger.NetPayable,
                diaryDescription,
                actor?.Id);
            if (posted)
            {
                TempData["Success"] = $"تم تعليم راتب {employeeName} كمُصروف وتسجيله في دفتر النقدية.";
                return RedirectToAction(nameof(Index), new { year, month });
            }
        }

        TempData["Success"] = $"تم تعليم راتب {employeeName} كمُصروف.";
        TempData["SuggestMoneyDiaryAmount"] = ledger.NetPayable.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
        TempData["SuggestMoneyDiaryDescription"] = diaryDescription;
        return RedirectToAction(nameof(Index), new { year, month });
    }
}
