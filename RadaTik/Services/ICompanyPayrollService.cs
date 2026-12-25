using RadaTik.Models.Business;

namespace RadaTik.Services;

public interface ICompanyPayrollService
{
    Task<PayrollMonthLedger> BuildMonthLedgerAsync(
        PayrollEmployee employee,
        int year,
        int month,
        PayrollPayment? payment,
        CancellationToken cancellationToken = default);

    Task<Dictionary<int, PayrollMonthLedger>> BuildLedgersForPaymentsAsync(
        IReadOnlyList<PayrollPayment> payments,
        IReadOnlyDictionary<int, PayrollEmployee> employeesById,
        CancellationToken cancellationToken = default);
}
