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

    private async Task<PayrollIndexViewModel> LoadMonthViewModelAsync(int companyNetworkId, int year, int month)
    {
        List<PayrollPayment> payments = await _context.PayrollPayments
            .AsNoTracking()
            .Include(p => p.PayrollEmployee)
            .Where(p => p.CompanyNetworkId == companyNetworkId && p.Year == year && p.Month == month)
            .OrderBy(p => p.PayrollEmployee!.FullName)
            .ToListAsync();

        Dictionary<int, PayrollEmployee> employeesById = payments
            .Where(p => p.PayrollEmployee != null)
            .ToDictionary(p => p.PayrollEmployeeId, p => p.PayrollEmployee!);

        Dictionary<int, PayrollMonthLedger> ledgers =
            await _payrollService.BuildLedgersForPaymentsAsync(payments, employeesById);

        List<PayrollPaymentRowViewModel> rows = payments.Select(p =>
        {
            ledgers.TryGetValue(p.Id, out PayrollMonthLedger? ledger);
            ledger ??= new PayrollMonthLedger
            {
                AccruedBase = p.BaseAmount,
                PaymentBonus = p.Bonus,
                PaymentDeduction = p.Deduction
            };

            return new PayrollPaymentRowViewModel
            {
                Id = p.Id,
                PayrollEmployeeId = p.PayrollEmployeeId,
                EmployeeName = p.PayrollEmployee?.FullName ?? "",
                EmploymentLabel = p.PayrollEmployee != null
                    ? CompanyPayrollService.EmploymentTypeLabel(p.PayrollEmployee.EmploymentType)
                    : "",
                BaseAmount = p.BaseAmount,
                Bonus = p.Bonus,
                Deduction = p.Deduction,
                NetAmount = p.NetAmount,
                Withdrawals = ledger.Withdrawals,
                Advances = ledger.Advances,
                TransactionBonus = ledger.TransactionBonus,
                TransactionDeduction = ledger.TransactionDeduction,
                NetPayable = ledger.NetPayable,
                IsPaid = p.IsPaid,
                PaidAt = p.PaidAt
            };
        }).ToList();

        return new PayrollIndexViewModel
        {
            Year = year,
            Month = month,
            TotalNet = rows.Sum(r => r.NetAmount),
            TotalNetPayable = rows.Sum(r => r.NetPayable),
            TotalPaid = rows.Where(r => r.IsPaid).Sum(r => r.NetPayable),
            TotalPending = rows.Where(r => !r.IsPaid).Sum(r => r.NetPayable),
            Rows = rows
        };
    }

    private async Task<List<PayrollSystemUserOptionViewModel>> LoadLinkableSystemUsersAsync(
        int companyNetworkId,
        int? excludePayrollEmployeeId)
    {
        List<int> networkIds = await _context.Networks
            .AsNoTracking()
            .Where(n => n.Id == companyNetworkId || n.ParentNetworkId == companyNetworkId)
            .Select(n => n.Id)
            .ToListAsync();

        HashSet<string> alreadyLinked = (await _context.PayrollEmployees
            .AsNoTracking()
            .Where(e => e.CompanyNetworkId == companyNetworkId
                        && e.ApplicationUserId != null
                        && (excludePayrollEmployeeId == null || e.Id != excludePayrollEmployeeId))
            .Select(e => e.ApplicationUserId!)
            .ToListAsync()).ToHashSet();

        List<ApplicationUser> users = await _context.Users
            .AsNoTracking()
            .Where(u => u.NetworkId != null && networkIds.Contains(u.NetworkId.Value) && u.IsActive)
            .OrderBy(u => u.FullName)
            .ThenBy(u => u.UserName)
            .ToListAsync();

        List<PayrollSystemUserOptionViewModel> result = [];
        foreach (ApplicationUser user in users)
        {
            if (alreadyLinked.Contains(user.Id))
            {
                continue;
            }

            IList<string> roles = await _userManager.GetRolesAsync(user);
            if (!roles.Any(r =>
                    r == RoleNames.CompanyEmployee || r == RoleNames.EmployeeLegacy))
            {
                continue;
            }

            result.Add(new PayrollSystemUserOptionViewModel
            {
                Id = user.Id,
                DisplayName = string.IsNullOrWhiteSpace(user.FullName)
                    ? user.UserName ?? user.Id
                    : $"{user.FullName} ({user.UserName})"
            });
        }

        return result;
    }

    private async Task<bool> ValidateUserLinkAsync(int companyNetworkId, string? applicationUserId, int? payrollEmployeeId)
    {
        if (string.IsNullOrWhiteSpace(applicationUserId))
        {
            return true;
        }

        bool taken = await _context.PayrollEmployees.AnyAsync(e =>
            e.CompanyNetworkId == companyNetworkId
            && e.ApplicationUserId == applicationUserId
            && (payrollEmployeeId == null || e.Id != payrollEmployeeId));
        if (taken)
        {
            TempData["Error"] = "حساب النظام مربوط بموظف آخر.";
            return false;
        }

        return true;
    }

    private static decimal NormalizeWeeklyHours(PayrollEmploymentType type, decimal weeklyWorkHours) =>
        type == PayrollEmploymentType.FullTime
            ? PayrollEmployee.FullTimeWeeklyHoursDefault
            : Math.Clamp(weeklyWorkHours, 1m, 168m);

    private static PayrollMonthLedgerSummaryViewModel MapLedgerSummary(PayrollMonthLedger ledger) => new()
    {
        AccruedBase = ledger.AccruedBase,
        PaymentBonus = ledger.PaymentBonus,
        PaymentDeduction = ledger.PaymentDeduction,
        TransactionBonus = ledger.TransactionBonus,
        TransactionDeduction = ledger.TransactionDeduction,
        Withdrawals = ledger.Withdrawals,
        Advances = ledger.Advances,
        NetPayable = ledger.NetPayable
    };

    private static string FormatRevisionDescription(PayrollSalaryRevision revision) =>
        revision.AdjustmentType == PayrollSalaryAdjustmentType.Percentage
            ? $"زيادة {revision.AdjustmentValue:0.##}%"
            : $"زيادة {revision.AdjustmentValue:N0} ل.س";

    private static (int Year, int Month) NormalizeYearMonth(int? year, int? month)
    {
        int y = year ?? DateTime.Today.Year;
        int m = month ?? DateTime.Today.Month;
        if (m < 1)
        {
            m = 1;
        }

        if (m > 12)
        {
            m = 12;
        }

        return (y, m);
    }
}
