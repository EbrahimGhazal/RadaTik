using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Models.Business;

namespace RadaTik.Services;

public sealed class FinancialStatementLine
{
    public string AccountCode { get; init; } = string.Empty;
    public string AccountName { get; init; } = string.Empty;
    public ChartOfAccountType AccountType { get; init; }
    public decimal Amount { get; init; }
}

public sealed class ProfitAndLossStatement
{
    public DateTime FromDate { get; init; }
    public DateTime ToDate { get; init; }
    public PricingCurrency Currency { get; init; }
    public IReadOnlyList<FinancialStatementLine> RevenueLines { get; init; } = [];
    public IReadOnlyList<FinancialStatementLine> ExpenseLines { get; init; } = [];
    public decimal TotalRevenue => RevenueLines.Sum(l => l.Amount);
    public decimal TotalExpense => ExpenseLines.Sum(l => l.Amount);
    public decimal NetIncome => TotalRevenue - TotalExpense;
}

public sealed class BalanceSheetStatement
{
    public DateTime AsOfDate { get; init; }
    public PricingCurrency Currency { get; init; }
    public IReadOnlyList<FinancialStatementLine> AssetLines { get; init; } = [];
    public IReadOnlyList<FinancialStatementLine> LiabilityLines { get; init; } = [];
    public IReadOnlyList<FinancialStatementLine> EquityLines { get; init; } = [];
    public decimal TotalAssets => AssetLines.Sum(l => l.Amount);
    public decimal TotalLiabilities => LiabilityLines.Sum(l => l.Amount);
    public decimal TotalEquity => EquityLines.Sum(l => l.Amount);
    public decimal RetainedEarnings { get; init; }
    public decimal BalancedEquity => TotalEquity + RetainedEarnings;
    public decimal TotalLiabilitiesAndEquity => TotalLiabilities + BalancedEquity;
}

public sealed class FinancialStatementService(ApplicationDbContext context) : IFinancialStatementService
{
    private readonly ApplicationDbContext _context = context;

    public async Task<ProfitAndLossStatement> BuildProfitAndLossAsync(
        int companyNetworkId,
        DateTime fromDate,
        DateTime toDate,
        PricingCurrency currency,
        CancellationToken ct = default)
    {
        PricingCurrency normalized = CashBoxHelper.NormalizeOperatingCurrency(currency);
        DateTime from = fromDate.Date;
        DateTime toExclusive = toDate.Date.AddDays(1);

        List<FinancialStatementLine> lines = await AggregateByAccountAsync(
            companyNetworkId,
            normalized,
            from,
            toExclusive,
            includeTypes: [ChartOfAccountType.Revenue, ChartOfAccountType.Expense],
            ct);

        return new ProfitAndLossStatement
        {
            FromDate = from,
            ToDate = toDate.Date,
            Currency = normalized,
            RevenueLines = lines
                .Where(l => l.AccountType == ChartOfAccountType.Revenue && l.Amount != 0m)
                .OrderBy(l => l.AccountCode)
                .ToList(),
            ExpenseLines = lines
                .Where(l => l.AccountType == ChartOfAccountType.Expense && l.Amount != 0m)
                .OrderBy(l => l.AccountCode)
                .ToList()
        };
    }

    public async Task<BalanceSheetStatement> BuildBalanceSheetAsync(
        int companyNetworkId,
        DateTime asOfDate,
        PricingCurrency currency,
        CancellationToken ct = default)
    {
        PricingCurrency normalized = CashBoxHelper.NormalizeOperatingCurrency(currency);
        DateTime toExclusive = asOfDate.Date.AddDays(1);

        List<FinancialStatementLine> lines = await AggregateByAccountAsync(
            companyNetworkId,
            normalized,
            fromInclusive: null,
            toExclusive,
            includeTypes:
            [
                ChartOfAccountType.Asset,
                ChartOfAccountType.Liability,
                ChartOfAccountType.Equity,
                ChartOfAccountType.Revenue,
                ChartOfAccountType.Expense
            ],
            ct);

        List<FinancialStatementLine> assets = lines
            .Where(l => l.AccountType == ChartOfAccountType.Asset && l.Amount != 0m)
            .OrderBy(l => l.AccountCode)
            .ToList();
        List<FinancialStatementLine> liabilities = lines
            .Where(l => l.AccountType == ChartOfAccountType.Liability && l.Amount != 0m)
            .OrderBy(l => l.AccountCode)
            .ToList();
        List<FinancialStatementLine> equity = lines
            .Where(l => l.AccountType == ChartOfAccountType.Equity && l.Amount != 0m)
            .OrderBy(l => l.AccountCode)
            .ToList();

        decimal revenue = lines
            .Where(l => l.AccountType == ChartOfAccountType.Revenue)
            .Sum(l => l.Amount);
        decimal expense = lines
            .Where(l => l.AccountType == ChartOfAccountType.Expense)
            .Sum(l => l.Amount);

        return new BalanceSheetStatement
        {
            AsOfDate = asOfDate.Date,
            Currency = normalized,
            AssetLines = assets,
            LiabilityLines = liabilities,
            EquityLines = equity,
            RetainedEarnings = revenue - expense
        };
    }

    private async Task<List<FinancialStatementLine>> AggregateByAccountAsync(
        int companyNetworkId,
        PricingCurrency currency,
        DateTime? fromInclusive,
        DateTime toExclusive,
        IReadOnlyCollection<ChartOfAccountType> includeTypes,
        CancellationToken ct)
    {
        var query =
            from entry in _context.JournalEntries.AsNoTracking()
            join line in _context.JournalEntryLines.AsNoTracking()
                on entry.Id equals line.JournalEntryId
            join account in _context.ChartOfAccounts.AsNoTracking()
                on line.ChartOfAccountId equals account.Id
            where entry.CompanyNetworkId == companyNetworkId
                  && entry.Status == JournalEntryStatus.Posted
                  && entry.Currency == currency
                  && entry.EntryDate < toExclusive
                  && includeTypes.Contains(account.AccountType)
            select new { entry.EntryDate, account.Code, account.Name, account.AccountType, line.Debit, line.Credit };

        if (fromInclusive.HasValue)
        {
            DateTime from = fromInclusive.Value;
            query = query.Where(x => x.EntryDate >= from);
        }

        var raw = await query.ToListAsync(ct);

        return raw
            .GroupBy(x => new { x.Code, x.Name, x.AccountType })
            .Select(g =>
            {
                decimal debit = g.Sum(x => x.Debit);
                decimal credit = g.Sum(x => x.Credit);
                decimal amount = g.Key.AccountType switch
                {
                    ChartOfAccountType.Asset or ChartOfAccountType.Expense => debit - credit,
                    _ => credit - debit
                };
                return new FinancialStatementLine
                {
                    AccountCode = g.Key.Code,
                    AccountName = g.Key.Name,
                    AccountType = g.Key.AccountType,
                    Amount = Math.Round(amount, 2, MidpointRounding.AwayFromZero)
                };
            })
            .ToList();
    }
}
