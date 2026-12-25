using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Models.Business;
using RadaTik.Services.CompanySettings;

namespace RadaTik.Services;

/// <summary>
/// عند إقفال الشهر: يرحّل مخصص زكاة من صافي ربح الفترة حسب سياسة الشركة (ل.س و/أو $).
/// </summary>
public sealed class ZakatPeriodPostingService(
    ApplicationDbContext context,
    ICompanyAccountingService ledger)
{
    private readonly ApplicationDbContext _context = context;
    private readonly ICompanyAccountingService _ledger = ledger;

    public async Task<(bool Success, string Message)> PostForMonthAsync(
        int companyNetworkId,
        int year,
        int month,
        string? userId,
        CancellationToken ct = default)
    {
        CompanyZakatPolicy? zakat = await _context.CompanyZakatPolicies
            .FirstOrDefaultAsync(z => z.CompanyNetworkId == companyNetworkId, ct);
        if (zakat == null)
        {
            return (true, string.Empty);
        }

        CompanySettingsService.NormalizeLegacyZakat(zakat);
        if (!zakat.EnabledSyp && !zakat.EnabledUsd)
        {
            return (true, string.Empty);
        }

        DateTime from = new(year, month, 1);
        DateTime to = from.AddMonths(1);
        int sourceId = year * 100 + month;

        List<string> notes = [];
        if (zakat.EnabledSyp)
        {
            (bool ok, string msg) = await PostCurrencyAsync(
                companyNetworkId, sourceId, from, to, PricingCurrency.SYP_New,
                zakat, userId, ct);
            if (!ok)
            {
                return (false, msg);
            }

            if (!string.IsNullOrWhiteSpace(msg))
            {
                notes.Add(msg);
            }
        }

        if (zakat.EnabledUsd)
        {
            // sourceId مختلف لكل عملة لتفادي تعارض SourceType/SourceId
            (bool ok, string msg) = await PostCurrencyAsync(
                companyNetworkId, sourceId + 1_000_000, from, to, PricingCurrency.USD,
                zakat, userId, ct);
            if (!ok)
            {
                return (false, msg);
            }

            if (!string.IsNullOrWhiteSpace(msg))
            {
                notes.Add(msg);
            }
        }

        return (true, notes.Count == 0 ? string.Empty : string.Join(" · ", notes));
    }

    private async Task<(bool Success, string Message)> PostCurrencyAsync(
        int companyNetworkId,
        int sourceId,
        DateTime periodStart,
        DateTime periodEnd,
        PricingCurrency currency,
        CompanyZakatPolicy zakat,
        string? userId,
        CancellationToken ct)
    {
        decimal netProfit = await ComputeNetProfitAsync(companyNetworkId, periodStart, periodEnd, currency, ct);
        bool isSyp = currency != PricingCurrency.USD;
        decimal rateOrAmount = isSyp ? zakat.AmountOrRateSyp : zakat.AmountOrRateUsd;

        // نسبة من الربح: لا مخصص عند خسارة/صفر. مبلغ ثابت: يُرحَّل بغض النظر عن الربح.
        if (zakat.Basis == CompanyZakatBasis.PercentOfNetProfit && netProfit <= 0m)
        {
            (bool cancelOk, string cancelMsg) = await _ledger.CancelSourceEntriesAsync(
                companyNetworkId, JournalSourceType.ZakatProvision, sourceId, ct);
            return cancelOk
                ? (true, string.Empty)
                : (false, cancelMsg);
        }

        decimal amount = zakat.Basis == CompanyZakatBasis.PercentOfNetProfit
            ? Math.Round(netProfit * rateOrAmount / 100m, 2, MidpointRounding.AwayFromZero)
            : Math.Round(rateOrAmount, 2, MidpointRounding.AwayFromZero);

        if (amount <= 0m)
        {
            (bool cancelOk, string cancelMsg) = await _ledger.CancelSourceEntriesAsync(
                companyNetworkId, JournalSourceType.ZakatProvision, sourceId, ct);
            return cancelOk
                ? (true, string.Empty)
                : (false, cancelMsg);
        }

        string label = isSyp ? "ل.س" : "$";
        (bool ok, string msg) = await _ledger.SyncPostedSourceEntryAsync(
            companyNetworkId,
            JournalSourceType.ZakatProvision,
            sourceId,
            periodEnd.AddDays(-1),
            $"مخصص زكاة {periodStart:yyyy/MM} ({label})",
            $"ZKT-{periodStart:yyyyMM}-{(isSyp ? "SYP" : "USD")}",
            currency,
            amount,
            CompanyAccountingService.ZakatExpenseAccountCode,
            CompanyAccountingService.ZakatPayableAccountCode,
            userId ?? string.Empty,
            ct);

        return ok
            ? (true, $"زكاة {label}: {amount:0.##}")
            : (false, msg);
    }

    private async Task<decimal> ComputeNetProfitAsync(
        int companyNetworkId,
        DateTime periodStart,
        DateTime periodEnd,
        PricingCurrency currency,
        CancellationToken ct)
    {
        PricingCurrency normalized = CashBoxHelper.NormalizeOperatingCurrency(currency);
        var rows = await _context.JournalEntryLines.AsNoTracking()
            .Where(line => line.JournalEntry!.CompanyNetworkId == companyNetworkId
                && line.JournalEntry.Status == JournalEntryStatus.Posted
                && line.JournalEntry.Currency == normalized
                && line.JournalEntry.EntryDate >= periodStart
                && line.JournalEntry.EntryDate < periodEnd
                && (line.ChartOfAccount!.AccountType == ChartOfAccountType.Revenue
                    || line.ChartOfAccount.AccountType == ChartOfAccountType.Expense))
            .Select(line => new { line.ChartOfAccount!.AccountType, line.Debit, line.Credit })
            .ToListAsync(ct);

        decimal revenue = rows
            .Where(r => r.AccountType == ChartOfAccountType.Revenue)
            .Sum(r => r.Credit - r.Debit);
        decimal expense = rows
            .Where(r => r.AccountType == ChartOfAccountType.Expense)
            .Sum(r => r.Debit - r.Credit);
        return revenue - expense;
    }
}
