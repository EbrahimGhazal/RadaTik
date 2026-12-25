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

public partial class MyPayrollController
{



    private async Task<PayrollEmployee?> ResolveEmployeeAsync(ApplicationUser user)

    {

        EmployeePayrollSelfHelper.SelfPayrollContext? self = await EmployeePayrollSelfHelper.ResolveSelfPayrollAsync(_context, user);

        if (self == null)

        {

            CompanyBusinessScopeHelper.CompanyScope? scope = await CompanyBusinessScopeHelper.ResolveAsync(

                HttpContext, _context, _userManager, User);

            if (scope == null)

            {

                return null;

            }



            await _hrIntegrationService.EnsurePayrollRecordForUserAsync(user, scope.CompanyNetworkId);

            self = await EmployeePayrollSelfHelper.ResolveSelfPayrollAsync(_context, user);

        }



        if (self == null)

        {

            return null;

        }



        return await _context.PayrollEmployees

            .AsNoTracking()

            .FirstAsync(e => e.Id == self.Employee.Id);

    }



    private async Task<EmployeeMyPayrollPageViewModel> BuildPageViewModelAsync(

        PayrollEmployee employee,

        ApplicationUser user,

        int year,

        int month)

    {

        EmployeePayrollSelfHelper.SelfPayrollContext? self = await EmployeePayrollSelfHelper.ResolveSelfPayrollAsync(_context, user);



        PayrollPayment? payment = await _context.PayrollPayments

            .AsNoTracking()

            .FirstOrDefaultAsync(p => p.PayrollEmployeeId == employee.Id && p.Year == year && p.Month == month);



        PayrollMonthLedger ledger = await _payrollService.BuildMonthLedgerAsync(employee, year, month, payment);



        List<PayrollTransaction> transactions = await _context.PayrollTransactions

            .AsNoTracking()

            .Where(t => t.PayrollEmployeeId == employee.Id && t.Year == year && t.Month == month)

            .OrderByDescending(t => t.TransactionDate)

            .ToListAsync();



        List<PayrollSalaryRevision> revisions = await _context.PayrollSalaryRevisions

            .AsNoTracking()

            .Where(r => r.PayrollEmployeeId == employee.Id)

            .OrderByDescending(r => r.EffectiveDate)

            .Take(15)

            .ToListAsync();



        List<PayrollPayment> recentPayments = await _context.PayrollPayments

            .AsNoTracking()

            .Where(p => p.PayrollEmployeeId == employee.Id)

            .OrderByDescending(p => p.Year)

            .ThenByDescending(p => p.Month)

            .Take(12)

            .ToListAsync();



        List<PayrollWithdrawalRequest> withdrawalRequests = await _context.PayrollWithdrawalRequests

            .AsNoTracking()

            .Where(r => r.PayrollEmployeeId == employee.Id)

            .OrderByDescending(r => r.CreatedAt)

            .Take(20)

            .ToListAsync();



        List<EmployeeWalletTransaction> walletTransactions = await _context.EmployeeWalletTransactions

            .AsNoTracking()

            .Where(t => t.PayrollEmployeeId == employee.Id)

            .OrderByDescending(t => t.CreatedAt)

            .Take(20)

            .ToListAsync();



        List<EmployeeWalletTopUpRequest> walletTopUpRequests = await _context.EmployeeWalletTopUpRequests

            .AsNoTracking()

            .Where(r => r.PayrollEmployeeId == employee.Id)

            .OrderByDescending(r => r.RequestedAt)

            .Take(15)

            .ToListAsync();



        decimal outstanding = await EmployeePayrollSelfHelper.GetOutstandingNetPayableAsync(

            _context, _payrollService, employee);



        decimal availableWithdrawal = await _withdrawalRequestService.GetAvailableWithdrawalAmountAsync(

            employee, year, month);



        PayrollMonthEmploymentPeriod period = CompanyPayrollService.GetEmploymentPeriod(employee, year, month);

        bool canRequestWalletTopUp = await _permissionService.HasPermissionAsync(User, "Payroll.WalletTopUp.Request");



        PayrollEmployeeDetailsViewModel details = new()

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

            LinkedUserName = user.UserName,

            LinkedApplicationUserId = user.Id,

            Year = year,

            Month = month,

            MonthPayment = payment,

            MonthSummary = EmployeePayrollSelfHelper.MapLedgerSummary(ledger),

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



        return new EmployeeMyPayrollPageViewModel

        {

            Details = details,

            CompanyName = self?.CompanyNetworkName ?? "",

            OutstandingNetPayable = outstanding,

            AvailableWithdrawal = availableWithdrawal,

            WalletBalance = employee.WalletBalance,

            CanRequestWalletTopUp = canRequestWalletTopUp,

            EmploymentPeriod = period,

            TerminationDate = employee.TerminationDate,

            RecentPayments = recentPayments,

            WithdrawalRequests = withdrawalRequests.Select(r => new PayrollWithdrawalRequestRowViewModel

            {

                Id = r.Id,

                Amount = r.Amount,

                Status = r.Status,

                StatusLabel = CompanyPayrollService.WithdrawalRequestStatusLabel(r.Status),

                Notes = r.Notes,

                ReviewNotes = r.ReviewNotes,

                CreatedAt = r.CreatedAt,

                ReviewedAt = r.ReviewedAt,

                Year = r.Year,

                Month = r.Month,

                CanCancel = r.Status == PayrollWithdrawalRequestStatus.Pending

            }).ToList(),

            WalletTopUpRequests = walletTopUpRequests.Select(r => new EmployeeWalletTopUpRequestRowViewModel

            {

                Id = r.Id,

                Amount = r.Amount,

                PlatformCommissionAmount = r.PlatformCommissionAmount,

                Status = r.Status,

                StatusLabel = PricingDisplay.EmployeeWalletTopUpRequestStatusLabel(r.Status),

                Notes = r.Notes,

                RequestedAt = r.RequestedAt,

                CanCancel = r.Status == EmployeeWalletTopUpRequestStatus.Pending

            }).ToList(),

            WalletTransactions = walletTransactions.Select(t => new EmployeeWalletTransactionRowViewModel

            {

                Id = t.Id,

                Amount = t.Amount,

                NewBalance = t.NewBalance,

                SourceLabel = PricingDisplay.EmployeeWalletTransactionSourceLabel(t.Source),

                CreatedAt = t.CreatedAt,

                Notes = t.Notes

            }).ToList()

        };

    }



    private static string FormatRevisionDescription(PayrollSalaryRevision revision) =>

        revision.AdjustmentType == PayrollSalaryAdjustmentType.Percentage

            ? $"زيادة {revision.AdjustmentValue:0.##}%"

            : $"زيادة {revision.AdjustmentValue:N0} ل.س";
}
