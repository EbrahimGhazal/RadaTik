using Microsoft.EntityFrameworkCore;
using global::RadaTik.Models;
using global::RadaTik.Models.Business;
using global::RadaTik.Services.Reports;
using global::RadaTik.Helpers;
using global::RadaTik.ViewModels.CompanyAdmin;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

public sealed partial class ReportsController
{
    private async Task<(string[] Headers, List<IReadOnlyList<string>> Rows)> QueryByKindAsync(
        CompanyReportKind kind,
        int companyNetworkId,
        List<int> networkIds,
        CompanyReportDateRange range,
        IReadOnlyList<string> selectedColumns,
        CancellationToken ct) => kind switch
    {
        CompanyReportKind.Subscribers => await QuerySubscribersAsync(networkIds, range, selectedColumns, ct),
        CompanyReportKind.Sectors => await QuerySectorsAsync(networkIds, range, selectedColumns, ct),
        CompanyReportKind.Receivers => await QueryReceiversAsync(networkIds, range, selectedColumns, ct),
        CompanyReportKind.Servers => await QueryServersAsync(networkIds, range, selectedColumns, ct),
        CompanyReportKind.Subcontractors => await QuerySubcontractorsAsync(networkIds, range, selectedColumns, ct),
        CompanyReportKind.MaintenanceRequests => await QueryMaintenanceRequestsAsync(networkIds, range, selectedColumns, ct),
        CompanyReportKind.SpeedChangeRequests => await QuerySpeedChangeRequestsAsync(networkIds, range, selectedColumns, ct),
        CompanyReportKind.RenewalRequests => await QueryRenewalRequestsAsync(networkIds, range, selectedColumns, ct),
        CompanyReportKind.InstallationInvoices => await QueryInstallationInvoicesAsync(networkIds, range, selectedColumns, ct),
        CompanyReportKind.MaintenanceInvoices => await QueryMaintenanceInvoicesAsync(networkIds, range, selectedColumns, ct),
        CompanyReportKind.PaymentTransactions => await QueryPaymentTransactionsAsync(networkIds, range, selectedColumns, ct),
        CompanyReportKind.MoneyDiary => await QueryMoneyDiaryAsync(companyNetworkId, range, selectedColumns, ct),
        CompanyReportKind.CashBoxDeposits => await QueryCashBoxDepositsAsync(networkIds, range, selectedColumns, ct),
        CompanyReportKind.CashBoxWithdrawals => await QueryCashBoxWithdrawalsAsync(networkIds, range, selectedColumns, ct),
        CompanyReportKind.WalletTransactions => await QueryWalletTransactionsAsync(companyNetworkId, range, selectedColumns, ct),
        CompanyReportKind.ClientWalletTopUps => await QueryClientWalletTopUpsAsync(networkIds, range, selectedColumns, ct),
        CompanyReportKind.WarehouseItems => await QueryWarehouseItemsAsync(companyNetworkId, range, selectedColumns, ct),
        CompanyReportKind.WarehouseMovements => await QueryWarehouseMovementsAsync(companyNetworkId, range, selectedColumns, ct),
        CompanyReportKind.MaterialPurchases => await QueryMaterialPurchasesAsync(companyNetworkId, range, selectedColumns, ct),
        CompanyReportKind.MaterialSales => await QueryMaterialSalesAsync(companyNetworkId, range, selectedColumns, ct),
        CompanyReportKind.ErpCustomers => await QueryErpCustomersAsync(companyNetworkId, range, selectedColumns, ct),
        CompanyReportKind.ErpSuppliers => await QueryErpSuppliersAsync(companyNetworkId, range, selectedColumns, ct),
        CompanyReportKind.PayrollEmployees => await QueryPayrollEmployeesAsync(companyNetworkId, range, selectedColumns, ct),
        CompanyReportKind.PayrollPayments => await QueryPayrollPaymentsAsync(companyNetworkId, range, selectedColumns, ct),
        CompanyReportKind.EmployeeTasks => await QueryEmployeeTasksAsync(companyNetworkId, range, selectedColumns, ct),
        CompanyReportKind.RewardPenalties => await QueryRewardPenaltiesAsync(companyNetworkId, range, selectedColumns, ct),
        CompanyReportKind.ChartOfAccounts => await QueryChartOfAccountsAsync(companyNetworkId, range, selectedColumns, ct),
        CompanyReportKind.JournalEntries => await QueryJournalEntriesAsync(companyNetworkId, range, selectedColumns, ct),
        _ => ([], [])
    };

    private async Task<(string[] Headers, List<IReadOnlyList<string>> Rows)> QueryMaintenanceRequestsAsync(
        List<int> networkIds, CompanyReportDateRange range, IReadOnlyList<string> cols, CancellationToken ct)
    {
        List<MaintenanceRequest> list = await _db.MaintenanceRequests
            .AsNoTracking()
            .Include(m => m.Client)
            .Include(m => m.AssignedTo)
            .Where(m => m.Client != null && m.Client.NetworkId.HasValue && networkIds.Contains(m.Client.NetworkId.Value))
            .Where(m => m.RequestDate >= range.FromInclusive && m.RequestDate <= range.ToInclusive)
            .OrderByDescending(m => m.RequestDate)
            .ThenBy(m => m.Id)
            .ToListAsync(ct);
        return ReportPrintColumns.BuildMaintenanceRequests(list, cols);
    }

    private async Task<(string[] Headers, List<IReadOnlyList<string>> Rows)> QuerySpeedChangeRequestsAsync(
        List<int> networkIds, CompanyReportDateRange range, IReadOnlyList<string> cols, CancellationToken ct)
    {
        List<SpeedChangeRequest> list = await _db.SpeedChangeRequests
            .AsNoTracking()
            .Include(s => s.Client)
            .Include(s => s.CurrentProfile)
            .Include(s => s.RequestedProfile)
            .Where(s => s.Client != null && s.Client.NetworkId.HasValue && networkIds.Contains(s.Client.NetworkId.Value))
            .Where(s => s.RequestDate >= range.FromInclusive && s.RequestDate <= range.ToInclusive)
            .OrderByDescending(s => s.RequestDate)
            .ThenBy(s => s.Id)
            .ToListAsync(ct);
        return ReportPrintColumns.BuildSpeedChangeRequests(list, cols);
    }

    private async Task<(string[] Headers, List<IReadOnlyList<string>> Rows)> QueryRenewalRequestsAsync(
        List<int> networkIds, CompanyReportDateRange range, IReadOnlyList<string> cols, CancellationToken ct)
    {
        List<CollectionPointRenewalRequest> list = await _db.CollectionPointRenewalRequests
            .AsNoTracking()
            .Include(r => r.Client)
            .Include(r => r.Network)
            .Include(r => r.RequestedByUser)
            .Where(r => networkIds.Contains(r.NetworkId))
            .Where(r => r.RequestedAt >= range.FromInclusive && r.RequestedAt <= range.ToInclusive)
            .OrderByDescending(r => r.RequestedAt)
            .ThenBy(r => r.Id)
            .ToListAsync(ct);
        return ReportPrintColumns.BuildRenewalRequests(list, cols);
    }

    private async Task<(string[] Headers, List<IReadOnlyList<string>> Rows)> QueryInstallationInvoicesAsync(
        List<int> networkIds, CompanyReportDateRange range, IReadOnlyList<string> cols, CancellationToken ct)
    {
        List<SubscriberInstallationInvoice> list = await _db.SubscriberInstallationInvoices
            .AsNoTracking()
            .Include(i => i.Client)
            .Include(i => i.Network)
            .Where(i => networkIds.Contains(i.NetworkId))
            .Where(i => i.CreatedAt >= range.FromInclusive && i.CreatedAt <= range.ToInclusive)
            .OrderByDescending(i => i.CreatedAt)
            .ThenBy(i => i.Id)
            .ToListAsync(ct);
        return ReportPrintColumns.BuildInstallationInvoices(list, cols);
    }

    private async Task<(string[] Headers, List<IReadOnlyList<string>> Rows)> QueryMaintenanceInvoicesAsync(
        List<int> networkIds, CompanyReportDateRange range, IReadOnlyList<string> cols, CancellationToken ct)
    {
        List<MaintenanceInvoice> list = await _db.MaintenanceInvoices
            .AsNoTracking()
            .Include(i => i.Client)
            .Include(i => i.Network)
            .Where(i => networkIds.Contains(i.NetworkId))
            .Where(i => i.CreatedAt >= range.FromInclusive && i.CreatedAt <= range.ToInclusive)
            .OrderByDescending(i => i.CreatedAt)
            .ThenBy(i => i.Id)
            .ToListAsync(ct);
        return ReportPrintColumns.BuildMaintenanceInvoices(list, cols);
    }

    private async Task<(string[] Headers, List<IReadOnlyList<string>> Rows)> QueryPaymentTransactionsAsync(
        List<int> networkIds, CompanyReportDateRange range, IReadOnlyList<string> cols, CancellationToken ct)
    {
        List<PaymentTransaction> list = await _db.PaymentTransactions
            .AsNoTracking()
            .Include(p => p.Client)
            .Include(p => p.Network)
            .Include(p => p.ReceivedByUser)
            .Where(p => p.NetworkId.HasValue && networkIds.Contains(p.NetworkId.Value))
            .Where(p => p.PaymentDate >= range.FromInclusive && p.PaymentDate <= range.ToInclusive)
            .OrderByDescending(p => p.PaymentDate)
            .ThenBy(p => p.Id)
            .ToListAsync(ct);
        return ReportPrintColumns.BuildPaymentTransactions(list, cols);
    }

    private async Task<(string[] Headers, List<IReadOnlyList<string>> Rows)> QueryMoneyDiaryAsync(
        int companyNetworkId, CompanyReportDateRange range, IReadOnlyList<string> cols, CancellationToken ct)
    {
        List<MoneyDiaryEntry> list = await _db.MoneyDiaryEntries
            .AsNoTracking()
            .Where(e => e.CompanyNetworkId == companyNetworkId)
            .Where(e => e.EntryDate >= range.FromInclusive && e.EntryDate <= range.ToInclusive)
            .OrderByDescending(e => e.EntryDate)
            .ThenBy(e => e.Id)
            .ToListAsync(ct);
        return ReportPrintColumns.BuildMoneyDiary(list, cols);
    }

    private async Task<(string[] Headers, List<IReadOnlyList<string>> Rows)> QueryCashBoxDepositsAsync(
        List<int> networkIds, CompanyReportDateRange range, IReadOnlyList<string> cols, CancellationToken ct)
    {
        List<int> boxIds = await _db.CashBoxes
            .AsNoTracking()
            .Where(b => b.OwnerType == CashBoxOwnerType.Network && networkIds.Contains(b.OwnerId))
            .Select(b => b.Id)
            .ToListAsync(ct);

        List<CashBoxDeposit> list = await _db.CashBoxDeposits
            .AsNoTracking()
            .Include(d => d.CashBox)
            .Include(d => d.DepositedByUser)
            .Where(d => boxIds.Contains(d.CashBoxId))
            .Where(d => d.DepositedAt >= range.FromInclusive && d.DepositedAt <= range.ToInclusive)
            .OrderByDescending(d => d.DepositedAt)
            .ThenBy(d => d.Id)
            .ToListAsync(ct);
        return ReportPrintColumns.BuildCashBoxDeposits(list, cols);
    }

    private async Task<(string[] Headers, List<IReadOnlyList<string>> Rows)> QueryCashBoxWithdrawalsAsync(
        List<int> networkIds, CompanyReportDateRange range, IReadOnlyList<string> cols, CancellationToken ct)
    {
        List<int> boxIds = await _db.CashBoxes
            .AsNoTracking()
            .Where(b => b.OwnerType == CashBoxOwnerType.Network && networkIds.Contains(b.OwnerId))
            .Select(b => b.Id)
            .ToListAsync(ct);

        List<CashBoxWithdrawal> list = await _db.CashBoxWithdrawals
            .AsNoTracking()
            .Include(w => w.CashBox)
            .Include(w => w.WithdrawnByUser)
            .Where(w => boxIds.Contains(w.CashBoxId))
            .Where(w => w.WithdrawnAt >= range.FromInclusive && w.WithdrawnAt <= range.ToInclusive)
            .OrderByDescending(w => w.WithdrawnAt)
            .ThenBy(w => w.Id)
            .ToListAsync(ct);
        return ReportPrintColumns.BuildCashBoxWithdrawals(list, cols);
    }

    private async Task<(string[] Headers, List<IReadOnlyList<string>> Rows)> QueryWalletTransactionsAsync(
        int companyNetworkId, CompanyReportDateRange range, IReadOnlyList<string> cols, CancellationToken ct)
    {
        List<NetworkWalletTransaction> list = await _db.NetworkWalletTransactions
            .AsNoTracking()
            .Include(t => t.CreatedByUser)
            .Where(t => t.NetworkId == companyNetworkId)
            .Where(t => t.CreatedAt >= range.FromInclusive && t.CreatedAt <= range.ToInclusive)
            .OrderByDescending(t => t.CreatedAt)
            .ThenBy(t => t.Id)
            .ToListAsync(ct);
        return ReportPrintColumns.BuildWalletTransactions(list, cols);
    }

    private async Task<(string[] Headers, List<IReadOnlyList<string>> Rows)> QueryClientWalletTopUpsAsync(
        List<int> networkIds, CompanyReportDateRange range, IReadOnlyList<string> cols, CancellationToken ct)
    {
        List<ClientWalletTopUpRequest> list = await _db.ClientWalletTopUpRequests
            .AsNoTracking()
            .Include(r => r.Client)
            .Include(r => r.Network)
            .Where(r => networkIds.Contains(r.NetworkId))
            .Where(r => r.RequestedAt >= range.FromInclusive && r.RequestedAt <= range.ToInclusive)
            .OrderByDescending(r => r.RequestedAt)
            .ThenBy(r => r.Id)
            .ToListAsync(ct);
        return ReportPrintColumns.BuildClientWalletTopUps(list, cols);
    }

    private async Task<(string[] Headers, List<IReadOnlyList<string>> Rows)> QueryWarehouseItemsAsync(
        int companyNetworkId, CompanyReportDateRange range, IReadOnlyList<string> cols, CancellationToken ct)
    {
        List<WarehouseItem> items = await _db.WarehouseItems
            .AsNoTracking()
            .Where(i => i.CompanyNetworkId == companyNetworkId)
            .Where(i => i.CreatedAt >= range.FromInclusive && i.CreatedAt <= range.ToInclusive)
            .OrderBy(i => i.Name)
            .ThenBy(i => i.Id)
            .ToListAsync(ct);

        List<int> ids = items.Select(i => i.Id).ToList();
        Dictionary<int, decimal> stocks = await _db.WarehouseMovements
            .AsNoTracking()
            .Where(m => m.CompanyNetworkId == companyNetworkId && ids.Contains(m.WarehouseItemId))
            .GroupBy(m => m.WarehouseItemId)
            .Select(g => new
            {
                ItemId = g.Key,
                Stock = g.Sum(m =>
                    m.MovementType == WarehouseMovementType.In ? m.Quantity
                    : m.MovementType == WarehouseMovementType.Out ? -m.Quantity
                    : m.Quantity)
            })
            .ToDictionaryAsync(x => x.ItemId, x => x.Stock, ct);

        List<(WarehouseItem Item, decimal Stock)> rows = items
            .Select(i => (i, stocks.TryGetValue(i.Id, out decimal s) ? s : 0m))
            .ToList();
        return ReportPrintColumns.BuildWarehouseItems(rows, cols);
    }

    private async Task<(string[] Headers, List<IReadOnlyList<string>> Rows)> QueryWarehouseMovementsAsync(
        int companyNetworkId, CompanyReportDateRange range, IReadOnlyList<string> cols, CancellationToken ct)
    {
        List<WarehouseMovement> list = await _db.WarehouseMovements
            .AsNoTracking()
            .Include(m => m.WarehouseItem)
            .Include(m => m.CreatedByUser)
            .Where(m => m.CompanyNetworkId == companyNetworkId)
            .Where(m => m.MovementDate >= range.FromInclusive && m.MovementDate <= range.ToInclusive)
            .OrderByDescending(m => m.MovementDate)
            .ThenBy(m => m.Id)
            .ToListAsync(ct);
        return ReportPrintColumns.BuildWarehouseMovements(list, cols);
    }

    private async Task<(string[] Headers, List<IReadOnlyList<string>> Rows)> QueryMaterialPurchasesAsync(
        int companyNetworkId, CompanyReportDateRange range, IReadOnlyList<string> cols, CancellationToken ct)
    {
        List<MaterialPurchaseInvoice> list = await _db.MaterialPurchaseInvoices
            .AsNoTracking()
            .Include(i => i.ErpSupplier)
            .Where(i => i.CompanyNetworkId == companyNetworkId)
            .Where(i => i.InvoiceDate >= range.FromInclusive && i.InvoiceDate <= range.ToInclusive)
            .OrderByDescending(i => i.InvoiceDate)
            .ThenBy(i => i.Id)
            .ToListAsync(ct);
        return ReportPrintColumns.BuildMaterialPurchases(list, cols);
    }

    private async Task<(string[] Headers, List<IReadOnlyList<string>> Rows)> QueryMaterialSalesAsync(
        int companyNetworkId, CompanyReportDateRange range, IReadOnlyList<string> cols, CancellationToken ct)
    {
        List<MaterialSalesInvoice> list = await _db.MaterialSalesInvoices
            .AsNoTracking()
            .Include(i => i.ErpCustomer)
            .Where(i => i.CompanyNetworkId == companyNetworkId)
            .Where(i => i.InvoiceDate >= range.FromInclusive && i.InvoiceDate <= range.ToInclusive)
            .OrderByDescending(i => i.InvoiceDate)
            .ThenBy(i => i.Id)
            .ToListAsync(ct);
        return ReportPrintColumns.BuildMaterialSales(list, cols);
    }

    private async Task<(string[] Headers, List<IReadOnlyList<string>> Rows)> QueryErpCustomersAsync(
        int companyNetworkId, CompanyReportDateRange range, IReadOnlyList<string> cols, CancellationToken ct)
    {
        List<ErpCustomer> list = await _db.ErpCustomers
            .AsNoTracking()
            .Where(c => c.CompanyNetworkId == companyNetworkId)
            .Where(c => c.CreatedAt >= range.FromInclusive && c.CreatedAt <= range.ToInclusive)
            .OrderBy(c => c.Name)
            .ThenBy(c => c.Id)
            .ToListAsync(ct);
        return ReportPrintColumns.BuildErpCustomers(list, cols);
    }

    private async Task<(string[] Headers, List<IReadOnlyList<string>> Rows)> QueryErpSuppliersAsync(
        int companyNetworkId, CompanyReportDateRange range, IReadOnlyList<string> cols, CancellationToken ct)
    {
        List<ErpSupplier> list = await _db.ErpSuppliers
            .AsNoTracking()
            .Where(s => s.CompanyNetworkId == companyNetworkId)
            .Where(s => s.CreatedAt >= range.FromInclusive && s.CreatedAt <= range.ToInclusive)
            .OrderBy(s => s.Name)
            .ThenBy(s => s.Id)
            .ToListAsync(ct);
        return ReportPrintColumns.BuildErpSuppliers(list, cols);
    }

    private async Task<(string[] Headers, List<IReadOnlyList<string>> Rows)> QueryPayrollEmployeesAsync(
        int companyNetworkId, CompanyReportDateRange range, IReadOnlyList<string> cols, CancellationToken ct)
    {
        List<PayrollEmployee> list = await _db.PayrollEmployees
            .AsNoTracking()
            .Where(e => e.CompanyNetworkId == companyNetworkId)
            .Where(e => e.CreatedAt >= range.FromInclusive && e.CreatedAt <= range.ToInclusive)
            .OrderBy(e => e.FullName)
            .ThenBy(e => e.Id)
            .ToListAsync(ct);
        return ReportPrintColumns.BuildPayrollEmployees(list, cols);
    }

    private async Task<(string[] Headers, List<IReadOnlyList<string>> Rows)> QueryPayrollPaymentsAsync(
        int companyNetworkId, CompanyReportDateRange range, IReadOnlyList<string> cols, CancellationToken ct)
    {
        List<PayrollPayment> list = await _db.PayrollPayments
            .AsNoTracking()
            .Include(p => p.PayrollEmployee)
            .Where(p => p.CompanyNetworkId == companyNetworkId)
            .Where(p => p.CreatedAt >= range.FromInclusive && p.CreatedAt <= range.ToInclusive)
            .OrderByDescending(p => p.Year).ThenByDescending(p => p.Month).ThenBy(p => p.Id)
            .ToListAsync(ct);
        return ReportPrintColumns.BuildPayrollPayments(list, cols);
    }

    private async Task<(string[] Headers, List<IReadOnlyList<string>> Rows)> QueryEmployeeTasksAsync(
        int companyNetworkId, CompanyReportDateRange range, IReadOnlyList<string> cols, CancellationToken ct)
    {
        List<CompanyEmployeeTask> list = await _db.CompanyEmployeeTasks
            .AsNoTracking()
            .Include(t => t.AssignedToUser)
            .Include(t => t.Client)
            .Where(t => t.CompanyNetworkId == companyNetworkId)
            .Where(t => t.CreatedAt >= range.FromInclusive && t.CreatedAt <= range.ToInclusive)
            .OrderByDescending(t => t.CreatedAt)
            .ThenBy(t => t.Id)
            .ToListAsync(ct);
        return ReportPrintColumns.BuildEmployeeTasks(list, cols);
    }

    private async Task<(string[] Headers, List<IReadOnlyList<string>> Rows)> QueryRewardPenaltiesAsync(
        int companyNetworkId, CompanyReportDateRange range, IReadOnlyList<string> cols, CancellationToken ct)
    {
        List<EmployeeRewardPenalty> list = await _db.EmployeeRewardPenalties
            .AsNoTracking()
            .Include(r => r.PayrollEmployee)
            .Where(r => r.CompanyNetworkId == companyNetworkId)
            .Where(r => r.CreatedAt >= range.FromInclusive && r.CreatedAt <= range.ToInclusive)
            .OrderByDescending(r => r.CreatedAt)
            .ThenBy(r => r.Id)
            .ToListAsync(ct);
        return ReportPrintColumns.BuildRewardPenalties(list, cols);
    }

    private async Task<(string[] Headers, List<IReadOnlyList<string>> Rows)> QueryChartOfAccountsAsync(
        int companyNetworkId, CompanyReportDateRange range, IReadOnlyList<string> cols, CancellationToken ct)
    {
        List<ChartOfAccount> list = await _db.ChartOfAccounts
            .AsNoTracking()
            .Include(a => a.ParentAccount)
            .Where(a => a.CompanyNetworkId == companyNetworkId)
            .Where(a => a.CreatedAt >= range.FromInclusive && a.CreatedAt <= range.ToInclusive)
            .OrderBy(a => a.Code)
            .ThenBy(a => a.Id)
            .ToListAsync(ct);
        return ReportPrintColumns.BuildChartOfAccounts(list, cols);
    }

    private async Task<(string[] Headers, List<IReadOnlyList<string>> Rows)> QueryJournalEntriesAsync(
        int companyNetworkId, CompanyReportDateRange range, IReadOnlyList<string> cols, CancellationToken ct)
    {
        List<JournalEntry> list = await _db.JournalEntries
            .AsNoTracking()
            .Where(e => e.CompanyNetworkId == companyNetworkId)
            .Where(e => e.EntryDate >= range.FromInclusive && e.EntryDate <= range.ToInclusive)
            .OrderByDescending(e => e.EntryDate)
            .ThenBy(e => e.Id)
            .ToListAsync(ct);
        return ReportPrintColumns.BuildJournalEntries(list, cols);
    }
}
