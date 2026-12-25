using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Domain.Erp;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Models.Business;
using RadaTik.Security;

namespace RadaTik.Services;

public sealed class ErpSummary
{
    public int ActiveEmployees { get; init; }
    public int ActiveErpCustomers { get; init; }
    public int ActivePortalClients { get; init; }
    public int ActiveErpSuppliers { get; init; }
    public int OpenTasks { get; init; }
    public int OverdueTasks { get; init; }
    public int TasksPending { get; init; }
    public int TasksInProgress { get; init; }
    public int TasksCompleted { get; init; }
    public int TasksCancelled { get; init; }
    public int PendingRewardPenalties { get; init; }
    public int RewardsPending { get; init; }
    public int RewardsSettled { get; init; }
    public int PenaltiesPending { get; init; }
    public int PenaltiesSettled { get; init; }
    public int ActivePayrollEmployees { get; init; }
    public int ActiveWarehouseItems { get; init; }
    public int UnpaidSalesInvoices { get; init; }
    public decimal UnpaidSalesTotal { get; init; }
    public decimal UnpaidSalesTotalSyp { get; init; }
    public decimal UnpaidSalesTotalUsd { get; init; }
    public int PaidSalesInvoices { get; init; }
    public decimal PaidSalesTotal { get; init; }
    public decimal PaidSalesTotalSyp { get; init; }
    public decimal PaidSalesTotalUsd { get; init; }
    public int UnpaidPurchaseInvoices { get; init; }
    public decimal UnpaidPurchaseTotalSyp { get; init; }
    public decimal UnpaidPurchaseTotalUsd { get; init; }
    public int PostedJournalEntriesThisMonth { get; init; }
    public int ChartOfAccountsCount { get; init; }
    public IReadOnlyList<ErpTrendMonth> SalesLast6Months { get; init; } = Array.Empty<ErpTrendMonth>();
    public IReadOnlyList<ErpTrendMonth> JournalsLast6Months { get; init; } = Array.Empty<ErpTrendMonth>();
}

public interface IErpSummaryService
{
    Task<ErpSummary> GetSummaryAsync(int companyNetworkId, CancellationToken ct = default);
}

public sealed class ErpSummaryService : IErpSummaryService
{
    private readonly ApplicationDbContext _context;

    public ErpSummaryService(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<ErpSummary> GetSummaryAsync(int companyNetworkId, CancellationToken ct = default)
    {
        List<int> networkIds = await _context.Networks.AsNoTracking()
            .Where(n => n.Id == companyNetworkId || n.ParentNetworkId == companyNetworkId)
            .Select(n => n.Id)
            .ToListAsync(ct);

        DateTime now = DateTime.UtcNow;
        DateTime todayDamascus = AppClock.Today;
        DateTime monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        DateTime trendFrom = monthStart.AddMonths(-(ErpHubCharts.DefaultMonths - 1));

        int activeEmployees = await CountActiveUsersInRolesAsync(
            networkIds,
            [RoleNames.CompanyEmployee, RoleNames.EmployeeLegacy],
            ct);
        int activePortalClients = await CountActiveUsersInRolesAsync(
            networkIds,
            [RoleNames.Client],
            ct);

        Dictionary<CompanyEmployeeTaskStatus, int> taskCounts = await _context.CompanyEmployeeTasks.AsNoTracking()
            .Where(t => t.CompanyNetworkId == companyNetworkId)
            .GroupBy(t => t.Status)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);

        int tasksPending = CountStatus(taskCounts, CompanyEmployeeTaskStatus.Pending);
        int tasksInProgress = CountStatus(taskCounts, CompanyEmployeeTaskStatus.InProgress);
        int tasksCompleted = CountStatus(taskCounts, CompanyEmployeeTaskStatus.Completed);
        int tasksCancelled = CountStatus(taskCounts, CompanyEmployeeTaskStatus.Cancelled);

        int overdueTasks = await _context.CompanyEmployeeTasks.AsNoTracking()
            .CountAsync(t =>
                t.CompanyNetworkId == companyNetworkId
                && t.DueDate != null
                && t.DueDate.Value.Date < todayDamascus
                && t.Status != CompanyEmployeeTaskStatus.Completed
                && t.Status != CompanyEmployeeTaskStatus.Cancelled, ct);

        var rewardRows = await _context.EmployeeRewardPenalties.AsNoTracking()
            .Where(r => r.CompanyNetworkId == companyNetworkId)
            .Select(r => new { r.Type, r.Status })
            .ToListAsync(ct);

        int rewardsPending = rewardRows.Count(r =>
            r.Type == EmployeeRewardPenaltyType.Reward && r.Status == EmployeeRewardPenaltyStatus.Pending);
        int penaltiesPending = rewardRows.Count(r =>
            r.Type == EmployeeRewardPenaltyType.Penalty && r.Status == EmployeeRewardPenaltyStatus.Pending);
        int rewardsSettled = rewardRows.Count(r =>
            r.Type == EmployeeRewardPenaltyType.Reward
            && (r.Status == EmployeeRewardPenaltyStatus.Approved
                || r.Status == EmployeeRewardPenaltyStatus.AppliedToPayroll));
        int penaltiesSettled = rewardRows.Count(r =>
            r.Type == EmployeeRewardPenaltyType.Penalty
            && (r.Status == EmployeeRewardPenaltyStatus.Approved
                || r.Status == EmployeeRewardPenaltyStatus.AppliedToPayroll));

        var salesRows = await _context.MaterialSalesInvoices.AsNoTracking()
            .Where(i => i.CompanyNetworkId == companyNetworkId && !i.IsCancelled)
            .Select(i => new { i.InvoiceDate, i.IsPaid, i.TotalAmount, i.Currency })
            .ToListAsync(ct);

        int unpaidSalesInvoices = salesRows.Count(i => !i.IsPaid);
        decimal unpaidSalesTotalSyp = salesRows.Where(i => !i.IsPaid && i.Currency != PricingCurrency.USD)
            .Sum(i => i.TotalAmount);
        decimal unpaidSalesTotalUsd = salesRows.Where(i => !i.IsPaid && i.Currency == PricingCurrency.USD)
            .Sum(i => i.TotalAmount);
        decimal unpaidSalesTotal = unpaidSalesTotalSyp; // عرض ل.س افتراضياً؛ استخدم الحقول المنفصلة في الواجهة
        int paidSalesInvoices = salesRows.Count(i => i.IsPaid);
        decimal paidSalesTotalSyp = salesRows.Where(i => i.IsPaid && i.Currency != PricingCurrency.USD)
            .Sum(i => i.TotalAmount);
        decimal paidSalesTotalUsd = salesRows.Where(i => i.IsPaid && i.Currency == PricingCurrency.USD)
            .Sum(i => i.TotalAmount);
        decimal paidSalesTotal = paidSalesTotalSyp;

        var unpaidPurchases = await _context.MaterialPurchaseInvoices.AsNoTracking()
            .Where(i => i.CompanyNetworkId == companyNetworkId && !i.IsCancelled && !i.IsPaid)
            .Select(i => new { i.TotalAmount, i.Currency })
            .ToListAsync(ct);
        int unpaidPurchaseInvoices = unpaidPurchases.Count;
        decimal unpaidPurchaseSyp = unpaidPurchases.Where(i => i.Currency != PricingCurrency.USD).Sum(i => i.TotalAmount);
        decimal unpaidPurchaseUsd = unpaidPurchases.Where(i => i.Currency == PricingCurrency.USD).Sum(i => i.TotalAmount);

        // مخطط الاتجاه بالليرة فقط حتى لا تُخلط مع الدولار في سلسلة واحدة
        IReadOnlyList<ErpTrendMonth> salesTrend = ErpHubCharts.FillLastMonths(
            now,
            ErpHubCharts.DefaultMonths,
            salesRows
                .Where(i => i.InvoiceDate >= trendFrom && i.Currency != PricingCurrency.USD)
                .Select(i => (
                    At: i.InvoiceDate,
                    Count: 1,
                    PaidAmount: i.IsPaid ? i.TotalAmount : 0m,
                    UnpaidAmount: i.IsPaid ? 0m : i.TotalAmount)));

        var journalDates = await _context.JournalEntries.AsNoTracking()
            .Where(j =>
                j.CompanyNetworkId == companyNetworkId
                && j.Status == JournalEntryStatus.Posted
                && ((j.PostedAt ?? j.EntryDate) >= trendFrom))
            .Select(j => j.PostedAt ?? j.EntryDate)
            .ToListAsync(ct);

        IReadOnlyList<ErpTrendMonth> journalTrend = ErpHubCharts.FillLastMonths(
            now,
            ErpHubCharts.DefaultMonths,
            journalDates.Select(d => (At: d, Count: 1, PaidAmount: 0m, UnpaidAmount: 0m)));

        int postedThisMonth = journalTrend.Count == 0
            ? 0
            : journalTrend[^1].Count;

        return new ErpSummary
        {
            ActiveEmployees = activeEmployees,
            ActiveErpCustomers = await _context.ErpCustomers.AsNoTracking()
                .CountAsync(c => c.CompanyNetworkId == companyNetworkId && c.IsActive, ct),
            ActivePortalClients = activePortalClients,
            ActiveErpSuppliers = await _context.ErpSuppliers.AsNoTracking()
                .CountAsync(s => s.CompanyNetworkId == companyNetworkId && s.IsActive, ct),
            OpenTasks = tasksPending + tasksInProgress,
            OverdueTasks = overdueTasks,
            TasksPending = tasksPending,
            TasksInProgress = tasksInProgress,
            TasksCompleted = tasksCompleted,
            TasksCancelled = tasksCancelled,
            PendingRewardPenalties = rewardsPending + penaltiesPending,
            RewardsPending = rewardsPending,
            RewardsSettled = rewardsSettled,
            PenaltiesPending = penaltiesPending,
            PenaltiesSettled = penaltiesSettled,
            ActivePayrollEmployees = await _context.PayrollEmployees.AsNoTracking()
                .CountAsync(e => e.CompanyNetworkId == companyNetworkId && e.IsActive, ct),
            ActiveWarehouseItems = await _context.WarehouseItems.AsNoTracking()
                .CountAsync(w => w.CompanyNetworkId == companyNetworkId && w.IsActive, ct),
            UnpaidSalesInvoices = unpaidSalesInvoices,
            UnpaidSalesTotal = unpaidSalesTotal,
            UnpaidSalesTotalSyp = unpaidSalesTotalSyp,
            UnpaidSalesTotalUsd = unpaidSalesTotalUsd,
            PaidSalesInvoices = paidSalesInvoices,
            PaidSalesTotal = paidSalesTotal,
            PaidSalesTotalSyp = paidSalesTotalSyp,
            PaidSalesTotalUsd = paidSalesTotalUsd,
            UnpaidPurchaseInvoices = unpaidPurchaseInvoices,
            UnpaidPurchaseTotalSyp = unpaidPurchaseSyp,
            UnpaidPurchaseTotalUsd = unpaidPurchaseUsd,
            PostedJournalEntriesThisMonth = postedThisMonth,
            ChartOfAccountsCount = await _context.ChartOfAccounts.AsNoTracking()
                .CountAsync(a => a.CompanyNetworkId == companyNetworkId && a.IsActive, ct),
            SalesLast6Months = salesTrend,
            JournalsLast6Months = journalTrend,
        };
    }

    private static int CountStatus(IReadOnlyDictionary<CompanyEmployeeTaskStatus, int> counts, CompanyEmployeeTaskStatus status)
    {
        return counts.TryGetValue(status, out int value) ? value : 0;
    }

    private async Task<int> CountActiveUsersInRolesAsync(
        IReadOnlyCollection<int> networkIds,
        IReadOnlyCollection<string> roleNames,
        CancellationToken ct)
    {
        return await (
            from user in _context.Users.AsNoTracking()
            join userRole in _context.UserRoles.AsNoTracking() on user.Id equals userRole.UserId
            join role in _context.Roles.AsNoTracking() on userRole.RoleId equals role.Id
            where user.IsActive
                && user.NetworkId != null
                && networkIds.Contains(user.NetworkId.Value)
                && role.Name != null
                && roleNames.Contains(role.Name)
            select user.Id
        ).Distinct().CountAsync(ct);
    }
}
