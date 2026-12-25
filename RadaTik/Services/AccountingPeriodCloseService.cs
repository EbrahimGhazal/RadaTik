using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RadaTik.Data;
using RadaTik.Models.Business;

namespace RadaTik.Services;

public sealed class AccountingPeriodCloseService
{
    private readonly ApplicationDbContext _context;
    private readonly IServiceProvider? _services;

    public AccountingPeriodCloseService(ApplicationDbContext context)
        : this(context, services: null!)
    {
    }

    public AccountingPeriodCloseService(ApplicationDbContext context, IServiceProvider? services)
    {
        _context = context;
        _services = services;
    }

    public async Task<bool> IsPeriodClosedAsync(
        int companyNetworkId,
        DateTime entryDate,
        CancellationToken ct = default)
    {
        int year = entryDate.Year;
        int month = entryDate.Month;
        return await _context.AccountingPeriodCloses.AsNoTracking()
            .AnyAsync(p => p.CompanyNetworkId == companyNetworkId
                           && p.Year == year
                           && p.Month == month, ct);
    }

    public async Task<(bool Allowed, string Message)> EnsurePeriodOpenAsync(
        int companyNetworkId,
        DateTime entryDate,
        CancellationToken ct = default)
    {
        if (!await IsPeriodClosedAsync(companyNetworkId, entryDate, ct))
        {
            return (true, string.Empty);
        }

        return (false, $"الفترة {entryDate:yyyy/MM} مقفلة — لا يمكن ترحيل أو تعديل قيودها.");
    }

    public async Task<IReadOnlyList<AccountingPeriodClose>> ListAsync(
        int companyNetworkId,
        CancellationToken ct = default) =>
        await _context.AccountingPeriodCloses.AsNoTracking()
            .Where(p => p.CompanyNetworkId == companyNetworkId)
            .OrderByDescending(p => p.Year)
            .ThenByDescending(p => p.Month)
            .ToListAsync(ct);

    public async Task<(bool Success, string Message)> CloseMonthAsync(
        int companyNetworkId,
        int year,
        int month,
        string? userId,
        string? notes,
        CancellationToken ct = default)
    {
        if (year < 2000 || year > 2100 || month is < 1 or > 12)
        {
            return (false, "شهر أو سنة غير صالحين.");
        }

        bool exists = await _context.AccountingPeriodCloses
            .AnyAsync(p => p.CompanyNetworkId == companyNetworkId && p.Year == year && p.Month == month, ct);
        if (exists)
        {
            return (false, "هذه الفترة مقفلة مسبقاً.");
        }

        string zakatMsg = string.Empty;
        if (_services != null)
        {
            ZakatPeriodPostingService zakat = _services.GetRequiredService<ZakatPeriodPostingService>();
            (bool zakatOk, string msg) = await zakat.PostForMonthAsync(
                companyNetworkId, year, month, userId, ct);
            if (!zakatOk)
            {
                return (false, $"تعذر ترحيل مخصص الزكاة قبل الإقفال: {msg}");
            }

            zakatMsg = msg;
        }

        _context.AccountingPeriodCloses.Add(new AccountingPeriodClose
        {
            CompanyNetworkId = companyNetworkId,
            Year = year,
            Month = month,
            ClosedAtUtc = DateTime.UtcNow,
            ClosedByUserId = string.IsNullOrWhiteSpace(userId) ? null : userId,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim()
        });
        await _context.SaveChangesAsync(ct);

        string suffix = string.IsNullOrWhiteSpace(zakatMsg) ? "" : $" — {zakatMsg}";
        return (true, $"تم إقفال {year:D4}/{month:D2}.{suffix}");
    }

    public async Task<(bool Success, string Message)> ReopenMonthAsync(
        int companyNetworkId,
        int id,
        CancellationToken ct = default)
    {
        AccountingPeriodClose? row = await _context.AccountingPeriodCloses
            .FirstOrDefaultAsync(p => p.Id == id && p.CompanyNetworkId == companyNetworkId, ct);
        if (row == null)
        {
            return (false, "سجل الإقفال غير موجود.");
        }

        if (_services != null)
        {
            ICompanyAccountingService ledger = _services.GetRequiredService<ICompanyAccountingService>();
            int sypSourceId = row.Year * 100 + row.Month;
            int usdSourceId = sypSourceId + 1_000_000;
            (bool sypOk, string sypMsg) = await ledger.CancelSourceEntriesAsync(
                companyNetworkId, JournalSourceType.ZakatProvision, sypSourceId, ct);
            if (!sypOk)
            {
                return (false, sypMsg);
            }

            (bool usdOk, string usdMsg) = await ledger.CancelSourceEntriesAsync(
                companyNetworkId, JournalSourceType.ZakatProvision, usdSourceId, ct);
            if (!usdOk)
            {
                return (false, usdMsg);
            }
        }

        _context.AccountingPeriodCloses.Remove(row);
        await _context.SaveChangesAsync(ct);
        return (true, $"أُعيد فتح {row.Year:D4}/{row.Month:D2} وأُلغي مخصص الزكاة إن وُجد.");
    }
}
