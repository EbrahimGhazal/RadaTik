using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Models.Business;

namespace RadaTik.Services;

public sealed class FinancialReconciliationSnapshot
{
    public decimal CashBoxBalanceSyp { get; init; }
    public decimal CashBoxBalanceUsd { get; init; }

    public decimal WalletBalanceSyp { get; init; }
    public decimal WalletBalanceUsd { get; init; }

    public decimal JournalCashBalanceSyp { get; init; }
    public decimal JournalCashBalanceUsd { get; init; }
    public decimal JournalWalletBalanceSyp { get; init; }
    public decimal JournalWalletBalanceUsd { get; init; }

    public decimal CashVsJournalVarianceSyp => CashBoxBalanceSyp - JournalCashBalanceSyp;
    public decimal CashVsJournalVarianceUsd => CashBoxBalanceUsd - JournalCashBalanceUsd;
    public decimal WalletVsJournalVarianceSyp => WalletBalanceSyp - JournalWalletBalanceSyp;
    public decimal WalletVsJournalVarianceUsd => WalletBalanceUsd - JournalWalletBalanceUsd;

    public decimal DiaryIncomeSypThisMonth { get; init; }
    public decimal DiaryExpenseSypThisMonth { get; init; }
    public decimal DiaryNetSypThisMonth => DiaryIncomeSypThisMonth - DiaryExpenseSypThisMonth;

    public decimal DiaryIncomeUsdThisMonth { get; init; }
    public decimal DiaryExpenseUsdThisMonth { get; init; }
    public decimal DiaryNetUsdThisMonth => DiaryIncomeUsdThisMonth - DiaryExpenseUsdThisMonth;

    public decimal UnpaidPurchaseTotalSyp { get; init; }
    public decimal UnpaidPurchaseTotalUsd { get; init; }
    public int UnpaidPurchaseCountSyp { get; init; }
    public int UnpaidPurchaseCountUsd { get; init; }

    public decimal UnpaidSalesTotalSyp { get; init; }
    public decimal UnpaidSalesTotalUsd { get; init; }
    public int UnpaidSalesCountSyp { get; init; }
    public int UnpaidSalesCountUsd { get; init; }

    public decimal MaterialPurchasePaidSypThisMonth { get; init; }
    public decimal MaterialPurchasePaidUsdThisMonth { get; init; }
    public decimal MaterialSalesPaidSypThisMonth { get; init; }
    public decimal MaterialSalesPaidUsdThisMonth { get; init; }

    public decimal SubscriptionRevenuePostedSypThisMonth { get; init; }
    public decimal SubscriptionRevenuePostedUsdThisMonth { get; init; }
    public decimal PayrollExpensePostedSypThisMonth { get; init; }

    // Backward-compatible aliases used by older views.
    public decimal CashBoxBalance => CashBoxBalanceSyp;
    public decimal CashBoxBalanceUsdAlias => CashBoxBalanceUsd;
    public decimal DiaryIncomeThisMonth => DiaryIncomeSypThisMonth;
    public decimal DiaryExpenseThisMonth => DiaryExpenseSypThisMonth;
    public decimal DiaryNetThisMonth => DiaryNetSypThisMonth;
    public decimal UnpaidPurchaseTotal => UnpaidPurchaseTotalSyp;
    public int UnpaidPurchaseCount => UnpaidPurchaseCountSyp + UnpaidPurchaseCountUsd;
    public decimal UnpaidSalesTotal => UnpaidSalesTotalSyp;
    public int UnpaidSalesCount => UnpaidSalesCountSyp + UnpaidSalesCountUsd;
    public decimal MaterialPurchasePaidThisMonth => MaterialPurchasePaidSypThisMonth;
    public decimal MaterialSalesPaidThisMonth => MaterialSalesPaidSypThisMonth;
}

public sealed class FinancialReconciliationService(ApplicationDbContext context) : IFinancialReconciliationService
{
    private readonly ApplicationDbContext _context = context;

    public async Task<FinancialReconciliationSnapshot> GetSnapshotAsync(
        int companyNetworkId,
        CancellationToken ct = default)
    {
        DateTime monthStart = new(DateTime.Today.Year, DateTime.Today.Month, 1);
        DateTime monthEnd = monthStart.AddMonths(1);

        CashBox? box = await CashBoxHelper.GetOrCreateCashBoxAsync(
            _context, CashBoxOwnerType.Network, companyNetworkId);
        decimal cashBalanceSyp = box?.Balance ?? 0m;
        decimal cashBalanceUsd = box?.BalanceUsd ?? 0m;

        Network? company = await _context.Networks.AsNoTracking()
            .FirstOrDefaultAsync(n => n.Id == companyNetworkId, ct);
        decimal walletSyp = company?.Balance ?? 0m;
        decimal walletUsd = company?.BalanceUsd ?? 0m;

        Dictionary<(PricingCurrency Currency, string Code), decimal> journalBalances =
            await LoadJournalAccountBalancesAsync(companyNetworkId, ct);

        decimal Journal(PricingCurrency currency, string code) =>
            journalBalances.GetValueOrDefault((currency, code), 0m);

        List<MoneyDiaryEntry> diary = await _context.MoneyDiaryEntries
            .AsNoTracking()
            .Where(e => e.CompanyNetworkId == companyNetworkId
                        && !e.IsVoided
                        && e.EntryDate >= monthStart
                        && e.EntryDate < monthEnd)
            .ToListAsync(ct);

        List<MaterialPurchaseInvoice> purchases = await _context.MaterialPurchaseInvoices
            .AsNoTracking()
            .Where(i => i.CompanyNetworkId == companyNetworkId && !i.IsCancelled)
            .ToListAsync(ct);

        List<MaterialSalesInvoice> sales = await _context.MaterialSalesInvoices
            .AsNoTracking()
            .Where(i => i.CompanyNetworkId == companyNetworkId && !i.IsCancelled)
            .ToListAsync(ct);

        List<MaterialPurchaseInvoice> unpaidPurchases = purchases.Where(i => !i.IsPaid).ToList();
        List<MaterialSalesInvoice> unpaidSales = sales.Where(i => !i.IsPaid).ToList();

        List<MaterialPurchaseInvoice> paidPurchasesThisMonth = purchases
            .Where(i => i.IsPaid && i.InvoiceDate >= monthStart && i.InvoiceDate < monthEnd)
            .ToList();
        List<MaterialSalesInvoice> paidSalesThisMonth = sales
            .Where(i => i.IsPaid && i.InvoiceDate >= monthStart && i.InvoiceDate < monthEnd)
            .ToList();

        var monthPosted = await _context.JournalEntries
            .AsNoTracking()
            .Include(e => e.Lines)
            .ThenInclude(l => l.ChartOfAccount)
            .Where(e => e.CompanyNetworkId == companyNetworkId
                        && e.Status == JournalEntryStatus.Posted
                        && e.EntryDate >= monthStart
                        && e.EntryDate < monthEnd)
            .ToListAsync(ct);

        decimal SumCredit(JournalSourceType source, PricingCurrency currency) =>
            monthPosted
                .Where(e => e.SourceType == source && e.Currency == currency)
                .SelectMany(e => e.Lines)
                .Sum(l => l.Credit);

        decimal SumDebit(JournalSourceType source, PricingCurrency currency) =>
            monthPosted
                .Where(e => e.SourceType == source && e.Currency == currency)
                .SelectMany(e => e.Lines)
                .Sum(l => l.Debit);

        return new FinancialReconciliationSnapshot
        {
            CashBoxBalanceSyp = cashBalanceSyp,
            CashBoxBalanceUsd = cashBalanceUsd,
            WalletBalanceSyp = walletSyp,
            WalletBalanceUsd = walletUsd,
            JournalCashBalanceSyp = Journal(PricingCurrency.SYP_New, CompanyAccountingService.CashAccountCode),
            JournalCashBalanceUsd = Journal(PricingCurrency.USD, CompanyAccountingService.CashAccountCode),
            JournalWalletBalanceSyp = Journal(PricingCurrency.SYP_New, CompanyAccountingService.WalletAccountCode),
            JournalWalletBalanceUsd = Journal(PricingCurrency.USD, CompanyAccountingService.WalletAccountCode),
            DiaryIncomeSypThisMonth = diary
                .Where(e => e.EntryType == MoneyDiaryEntryType.Income && e.Currency == PricingCurrency.SYP_New)
                .Sum(e => e.Amount),
            DiaryExpenseSypThisMonth = diary
                .Where(e => e.EntryType == MoneyDiaryEntryType.Expense && e.Currency == PricingCurrency.SYP_New)
                .Sum(e => e.Amount),
            DiaryIncomeUsdThisMonth = diary
                .Where(e => e.EntryType == MoneyDiaryEntryType.Income && e.Currency == PricingCurrency.USD)
                .Sum(e => e.Amount),
            DiaryExpenseUsdThisMonth = diary
                .Where(e => e.EntryType == MoneyDiaryEntryType.Expense && e.Currency == PricingCurrency.USD)
                .Sum(e => e.Amount),
            UnpaidPurchaseTotalSyp = unpaidPurchases
                .Where(i => i.Currency == PricingCurrency.SYP_New)
                .Sum(i => i.TotalAmount),
            UnpaidPurchaseTotalUsd = unpaidPurchases
                .Where(i => i.Currency == PricingCurrency.USD)
                .Sum(i => i.TotalAmount),
            UnpaidPurchaseCountSyp = unpaidPurchases.Count(i => i.Currency == PricingCurrency.SYP_New),
            UnpaidPurchaseCountUsd = unpaidPurchases.Count(i => i.Currency == PricingCurrency.USD),
            UnpaidSalesTotalSyp = unpaidSales
                .Where(i => i.Currency == PricingCurrency.SYP_New)
                .Sum(i => i.TotalAmount),
            UnpaidSalesTotalUsd = unpaidSales
                .Where(i => i.Currency == PricingCurrency.USD)
                .Sum(i => i.TotalAmount),
            UnpaidSalesCountSyp = unpaidSales.Count(i => i.Currency == PricingCurrency.SYP_New),
            UnpaidSalesCountUsd = unpaidSales.Count(i => i.Currency == PricingCurrency.USD),
            MaterialPurchasePaidSypThisMonth = paidPurchasesThisMonth
                .Where(i => i.Currency == PricingCurrency.SYP_New)
                .Sum(i => i.TotalAmount),
            MaterialPurchasePaidUsdThisMonth = paidPurchasesThisMonth
                .Where(i => i.Currency == PricingCurrency.USD)
                .Sum(i => i.TotalAmount),
            MaterialSalesPaidSypThisMonth = paidSalesThisMonth
                .Where(i => i.Currency == PricingCurrency.SYP_New)
                .Sum(i => i.TotalAmount),
            MaterialSalesPaidUsdThisMonth = paidSalesThisMonth
                .Where(i => i.Currency == PricingCurrency.USD)
                .Sum(i => i.TotalAmount),
            SubscriptionRevenuePostedSypThisMonth = SumCredit(
                JournalSourceType.SubscriptionCollected, PricingCurrency.SYP_New),
            SubscriptionRevenuePostedUsdThisMonth = SumCredit(
                JournalSourceType.SubscriptionCollected, PricingCurrency.USD),
            PayrollExpensePostedSypThisMonth = SumDebit(
                JournalSourceType.PayrollPayment, PricingCurrency.SYP_New)
        };
    }

    private async Task<Dictionary<(PricingCurrency Currency, string Code), decimal>> LoadJournalAccountBalancesAsync(
        int companyNetworkId,
        CancellationToken ct)
    {
        var lines = await (
            from entry in _context.JournalEntries.AsNoTracking()
            join line in _context.Set<JournalEntryLine>().AsNoTracking()
                on entry.Id equals line.JournalEntryId
            join account in _context.ChartOfAccounts.AsNoTracking()
                on line.ChartOfAccountId equals account.Id
            where entry.CompanyNetworkId == companyNetworkId
                  && entry.Status == JournalEntryStatus.Posted
                  && (account.Code == CompanyAccountingService.CashAccountCode
                      || account.Code == CompanyAccountingService.WalletAccountCode)
            select new
            {
                entry.Currency,
                account.Code,
                line.Debit,
                line.Credit
            }).ToListAsync(ct);

        return lines
            .GroupBy(x => (x.Currency, x.Code))
            .ToDictionary(
                g => g.Key,
                g => g.Sum(x => x.Debit - x.Credit));
    }
}
