using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Domain.Erp;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Models.Business;

namespace RadaTik.Services;

public sealed class ErpSalesByCustomerRow
{
    public int? ErpCustomerId { get; init; }
    public string CustomerName { get; init; } = string.Empty;
    public int InvoiceCount { get; init; }
    public decimal TotalSyp { get; init; }
    public decimal TotalUsd { get; init; }
    public decimal UnpaidSyp { get; init; }
    public decimal UnpaidUsd { get; init; }

    /// <summary>توافق مؤقت مع واجهات العرض القديمة ذات العمود الواحد.</summary>
    public decimal TotalAmount => TotalSyp + TotalUsd;
    public decimal UnpaidAmount => UnpaidSyp + UnpaidUsd;
}

public sealed class ErpPurchasesBySupplierRow
{
    public int? ErpSupplierId { get; init; }
    public string SupplierName { get; init; } = string.Empty;
    public int InvoiceCount { get; init; }
    public decimal TotalSyp { get; init; }
    public decimal TotalUsd { get; init; }
    public decimal UnpaidSyp { get; init; }
    public decimal UnpaidUsd { get; init; }
}

public sealed class ErpUnpaidPurchaseRow
{
    public int InvoiceId { get; init; }
    public DateTime InvoiceDate { get; init; }
    public string SupplierName { get; init; } = string.Empty;
    public decimal TotalAmount { get; init; }
    public PricingCurrency Currency { get; init; }
    public int DaysOutstanding { get; init; }
}

public sealed class ErpUnpaidSalesRow
{
    public int InvoiceId { get; init; }
    public DateTime InvoiceDate { get; init; }
    public string CustomerName { get; init; } = string.Empty;
    public decimal TotalAmount { get; init; }
    public PricingCurrency Currency { get; init; }
    public int DaysOutstanding { get; init; }
}

public sealed class ErpEmployeeTaskPerformanceRow
{
    public string UserId { get; init; } = string.Empty;
    public string EmployeeName { get; init; } = string.Empty;
    public int TotalTasks { get; init; }
    public int CompletedTasks { get; init; }
    public int OpenTasks { get; init; }
    public int OverdueTasks { get; init; }
    public int RewardsCount { get; init; }
    public int PenaltiesCount { get; init; }
}

public sealed class ErpReportsData
{
    public IReadOnlyList<ErpSalesByCustomerRow> SalesByCustomer { get; init; } = Array.Empty<ErpSalesByCustomerRow>();
    public IReadOnlyList<ErpUnpaidSalesRow> UnpaidSales { get; init; } = Array.Empty<ErpUnpaidSalesRow>();
    public IReadOnlyList<ErpPurchasesBySupplierRow> PurchasesBySupplier { get; init; } = Array.Empty<ErpPurchasesBySupplierRow>();
    public IReadOnlyList<ErpUnpaidPurchaseRow> UnpaidPurchases { get; init; } = Array.Empty<ErpUnpaidPurchaseRow>();
    public IReadOnlyList<ErpEmployeeTaskPerformanceRow> EmployeePerformance { get; init; } = Array.Empty<ErpEmployeeTaskPerformanceRow>();
    public decimal UnpaidSalesGrandTotalSyp { get; init; }
    public decimal UnpaidSalesGrandTotalUsd { get; init; }
    public decimal UnpaidPurchasesGrandTotalSyp { get; init; }
    public decimal UnpaidPurchasesGrandTotalUsd { get; init; }

    /// <summary>توافق مؤقت مع واجهات العرض القديمة ذات الإجمالي الواحد.</summary>
    public decimal UnpaidSalesGrandTotal => UnpaidSalesGrandTotalSyp + UnpaidSalesGrandTotalUsd;
}

public interface IErpReportService
{
    Task<ErpReportsData> GetReportsAsync(
        int companyNetworkId,
        DateTime? fromDate = null,
        DateTime? toDate = null,
        CancellationToken ct = default);
}

public sealed class ErpReportService : IErpReportService
{
    private readonly ApplicationDbContext _context;

    public ErpReportService(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<ErpReportsData> GetReportsAsync(
        int companyNetworkId,
        DateTime? fromDate = null,
        DateTime? toDate = null,
        CancellationToken ct = default)
    {
        DateTime now = DateTime.UtcNow;
        DateTime todayDamascus = AppClock.Today;
        DateTime from = fromDate?.Date ?? now.AddMonths(-3).Date;
        DateTime to = toDate?.Date.AddDays(1).AddTicks(-1) ?? now;

        IQueryable<MaterialSalesInvoice> salesQuery = _context.MaterialSalesInvoices.AsNoTracking()
            .Include(i => i.ErpCustomer)
            .Where(i =>
                i.CompanyNetworkId == companyNetworkId
                && !i.IsCancelled
                && i.InvoiceDate >= from
                && i.InvoiceDate <= to);

        List<MaterialSalesInvoice> salesInvoices = await salesQuery.ToListAsync(ct);

        List<ErpSalesByCustomerRow> salesByCustomer = salesInvoices
            .GroupBy(i => new { i.ErpCustomerId, Name = i.ErpCustomer?.Name ?? i.CustomerName ?? "—" })
            .Select(g =>
            {
                ErpAmountSplit.Totals total = ErpAmountSplit.Of(g.Select(x => (x.TotalAmount, x.Currency)));
                ErpAmountSplit.Totals unpaid = ErpAmountSplit.Of(
                    g.Where(x => !x.IsPaid).Select(x => (x.TotalAmount, x.Currency)));
                return new ErpSalesByCustomerRow
                {
                    ErpCustomerId = g.Key.ErpCustomerId,
                    CustomerName = g.Key.Name,
                    InvoiceCount = g.Count(),
                    TotalSyp = total.Syp,
                    TotalUsd = total.Usd,
                    UnpaidSyp = unpaid.Syp,
                    UnpaidUsd = unpaid.Usd,
                };
            })
            .OrderByDescending(r => r.TotalSyp)
            .ThenByDescending(r => r.TotalUsd)
            .ToList();

        List<ErpUnpaidSalesRow> unpaidSales = await _context.MaterialSalesInvoices.AsNoTracking()
            .Where(i =>
                i.CompanyNetworkId == companyNetworkId
                && !i.IsPaid
                && !i.IsCancelled)
            .OrderBy(i => i.InvoiceDate)
            .Select(i => new ErpUnpaidSalesRow
            {
                InvoiceId = i.Id,
                InvoiceDate = i.InvoiceDate,
                CustomerName = i.CustomerName ?? "—",
                TotalAmount = i.TotalAmount,
                Currency = i.Currency,
                DaysOutstanding = (int)(now - i.InvoiceDate).TotalDays,
            })
            .ToListAsync(ct);

        ErpAmountSplit.Totals unpaidSalesTotals = ErpAmountSplit.Of(
            unpaidSales.Select(r => (r.TotalAmount, r.Currency)));

        IQueryable<MaterialPurchaseInvoice> purchaseQuery = _context.MaterialPurchaseInvoices.AsNoTracking()
            .Include(i => i.ErpSupplier)
            .Where(i =>
                i.CompanyNetworkId == companyNetworkId
                && !i.IsCancelled
                && i.InvoiceDate >= from
                && i.InvoiceDate <= to);

        List<MaterialPurchaseInvoice> purchaseInvoices = await purchaseQuery.ToListAsync(ct);
        List<ErpPurchasesBySupplierRow> purchasesBySupplier = purchaseInvoices
            .GroupBy(i => new { i.ErpSupplierId, Name = i.ErpSupplier?.Name ?? i.SupplierName ?? "—" })
            .Select(g =>
            {
                ErpAmountSplit.Totals total = ErpAmountSplit.Of(g.Select(x => (x.TotalAmount, x.Currency)));
                ErpAmountSplit.Totals unpaid = ErpAmountSplit.Of(
                    g.Where(x => !x.IsPaid).Select(x => (x.TotalAmount, x.Currency)));
                return new ErpPurchasesBySupplierRow
                {
                    ErpSupplierId = g.Key.ErpSupplierId,
                    SupplierName = g.Key.Name,
                    InvoiceCount = g.Count(),
                    TotalSyp = total.Syp,
                    TotalUsd = total.Usd,
                    UnpaidSyp = unpaid.Syp,
                    UnpaidUsd = unpaid.Usd,
                };
            })
            .OrderByDescending(r => r.TotalSyp)
            .ThenByDescending(r => r.TotalUsd)
            .ToList();

        List<ErpUnpaidPurchaseRow> unpaidPurchases = await _context.MaterialPurchaseInvoices.AsNoTracking()
            .Where(i =>
                i.CompanyNetworkId == companyNetworkId
                && !i.IsPaid
                && !i.IsCancelled)
            .OrderBy(i => i.InvoiceDate)
            .Select(i => new ErpUnpaidPurchaseRow
            {
                InvoiceId = i.Id,
                InvoiceDate = i.InvoiceDate,
                SupplierName = i.SupplierName ?? "—",
                TotalAmount = i.TotalAmount,
                Currency = i.Currency,
                DaysOutstanding = (int)(now - i.InvoiceDate).TotalDays,
            })
            .ToListAsync(ct);

        ErpAmountSplit.Totals unpaidPurchaseTotals = ErpAmountSplit.Of(
            unpaidPurchases.Select(r => (r.TotalAmount, r.Currency)));

        List<CompanyEmployeeTask> tasks = await _context.CompanyEmployeeTasks.AsNoTracking()
            .Include(t => t.AssignedToUser)
            .Where(t => t.CompanyNetworkId == companyNetworkId)
            .ToListAsync(ct);

        Dictionary<string, (int Rewards, int Penalties)> rewardStats = await _context.EmployeeRewardPenalties.AsNoTracking()
            .Include(r => r.PayrollEmployee)
            .Where(r =>
                r.CompanyNetworkId == companyNetworkId
                && r.Status == EmployeeRewardPenaltyStatus.AppliedToPayroll)
            .GroupBy(r => r.PayrollEmployee!.ApplicationUserId ?? string.Empty)
            .Select(g => new
            {
                UserId = g.Key,
                Rewards = g.Count(x => x.Type == EmployeeRewardPenaltyType.Reward),
                Penalties = g.Count(x => x.Type == EmployeeRewardPenaltyType.Penalty),
            })
            .ToDictionaryAsync(x => x.UserId, x => (x.Rewards, x.Penalties), ct);

        List<ErpEmployeeTaskPerformanceRow> employeePerformance = tasks
            .GroupBy(t => new { t.AssignedToUserId, Name = t.AssignedToUser?.FullName ?? t.AssignedToUser?.UserName ?? t.AssignedToUserId })
            .Select(g =>
            {
                rewardStats.TryGetValue(g.Key.AssignedToUserId, out (int Rewards, int Penalties) rp);
                return new ErpEmployeeTaskPerformanceRow
                {
                    UserId = g.Key.AssignedToUserId,
                    EmployeeName = g.Key.Name,
                    TotalTasks = g.Count(),
                    CompletedTasks = g.Count(t => t.Status == CompanyEmployeeTaskStatus.Completed),
                    OpenTasks = g.Count(t =>
                        t.Status == CompanyEmployeeTaskStatus.Pending
                        || t.Status == CompanyEmployeeTaskStatus.InProgress),
                    OverdueTasks = g.Count(t =>
                        t.DueDate != null
                        && t.DueDate.Value.Date < todayDamascus
                        && t.Status != CompanyEmployeeTaskStatus.Completed
                        && t.Status != CompanyEmployeeTaskStatus.Cancelled),
                    RewardsCount = rp.Rewards,
                    PenaltiesCount = rp.Penalties,
                };
            })
            .OrderByDescending(r => r.OpenTasks)
            .ThenByDescending(r => r.TotalTasks)
            .ToList();

        return new ErpReportsData
        {
            SalesByCustomer = salesByCustomer,
            UnpaidSales = unpaidSales,
            PurchasesBySupplier = purchasesBySupplier,
            UnpaidPurchases = unpaidPurchases,
            EmployeePerformance = employeePerformance,
            UnpaidSalesGrandTotalSyp = unpaidSalesTotals.Syp,
            UnpaidSalesGrandTotalUsd = unpaidSalesTotals.Usd,
            UnpaidPurchasesGrandTotalSyp = unpaidPurchaseTotals.Syp,
            UnpaidPurchasesGrandTotalUsd = unpaidPurchaseTotals.Usd,
        };
    }
}
