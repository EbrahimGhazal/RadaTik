using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Models.Business;

namespace RadaTik.Services;

public sealed class CompanyAccountingService : ICompanyAccountingService
{
    public const string CashAccountCode = "1000";
    public const string AccountsReceivableAccountCode = "1100";
    public const string InventoryAccountCode = "1200";
    public const string WalletAccountCode = "1300";
    public const string AccountsPayableAccountCode = "2000";
    public const string CapitalAccountCode = "3000";
    public const string SalesRevenueAccountCode = "4000";
    public const string ServiceRevenueAccountCode = "4100";
    public const string SalaryExpenseAccountCode = "5100";
    public const string PurchaseExpenseAccountCode = "5200";
    public const string CogsAccountCode = "5250";
    public const string InventoryAdjustmentAccountCode = "5280";
    public const string CommissionExpenseAccountCode = "5300";
    public const string ZakatExpenseAccountCode = "5350";
    public const string ZakatPayableAccountCode = "2100";

    private readonly ApplicationDbContext _context;
    private readonly AccountingPeriodCloseService _periodCloses;

    public CompanyAccountingService(
        ApplicationDbContext context,
        AccountingPeriodCloseService periodCloses)
    {
        _context = context;
        _periodCloses = periodCloses;
    }

    public async Task<bool> HasOpeningCapitalAsync(int companyNetworkId, CancellationToken ct = default)
    {
        return await _context.JournalEntries.AsNoTracking()
            .AnyAsync(
                e => e.CompanyNetworkId == companyNetworkId
                     && e.SourceType == JournalSourceType.OpeningCapital
                     && e.SourceId == companyNetworkId
                     && e.Status == JournalEntryStatus.Posted,
                ct);
    }

    /// <summary>
    /// قيد افتتاحي لمرة واحدة: مدين الصندوق أو محفظة الشركة، دائن رأس المال.
    /// </summary>
    public async Task<(bool Success, string Message)> PostOpeningCapitalAsync(
        int companyNetworkId,
        decimal amount,
        PricingCurrency currency,
        string debitAccountCode,
        string userId,
        CancellationToken ct = default)
    {
        if (debitAccountCode is not (CashAccountCode or WalletAccountCode))
        {
            return (false, "مصدر رأس المال يجب أن يكون الصندوق أو محفظة الشركة.");
        }

        if (await HasOpeningCapitalAsync(companyNetworkId, ct))
        {
            return (false, "تم تسجيل قيد رأس المال مسبقاً.");
        }

        await EnsureDefaultChartOfAccountsAsync(companyNetworkId, ct);

        return await SyncPostedSourceEntryAsync(
            companyNetworkId,
            JournalSourceType.OpeningCapital,
            companyNetworkId,
            DateTime.Today,
            "قيد افتتاحي — رأس مال الشركة",
            $"OCAP-{companyNetworkId}",
            currency,
            amount,
            debitAccountCode,
            CapitalAccountCode,
            userId,
            ct);
    }

    public async Task EnsureDefaultChartOfAccountsAsync(int companyNetworkId, CancellationToken ct = default)
    {
        List<ChartOfAccount> defaults = BuildDefaultAccounts(companyNetworkId);
        List<string> existingCodes = await _context.ChartOfAccounts
            .Where(a => a.CompanyNetworkId == companyNetworkId)
            .Select(a => a.Code)
            .ToListAsync(ct);

        List<ChartOfAccount> missing = defaults
            .Where(account => !existingCodes.Contains(account.Code))
            .ToList();
        if (missing.Count == 0)
        {
            return;
        }

        _context.ChartOfAccounts.AddRange(missing);
        await _context.SaveChangesAsync(ct);
    }

    /// <summary>
    /// يرحّل قيداً متوازناً لمستند واحد. الدفع النقدي يستخدم الصندوق، ودفع المحفظة يستخدم حساب الرصيد دون الصندوق.
    /// </summary>
    public async Task<(bool Success, string Message)> SyncPostedSourceEntryAsync(
        int companyNetworkId,
        JournalSourceType sourceType,
        int sourceId,
        DateTime entryDate,
        string description,
        string? referenceNumber,
        PricingCurrency currency,
        decimal amount,
        string debitAccountCode,
        string creditAccountCode,
        string userId,
        CancellationToken ct = default)
    {
        if (sourceType == JournalSourceType.None || sourceId <= 0)
        {
            return (false, "مصدر القيد غير محدد.");
        }

        (bool periodOpen, string periodMsg) = await _periodCloses.EnsurePeriodOpenAsync(
            companyNetworkId, entryDate, ct);
        if (!periodOpen)
        {
            return (false, periodMsg);
        }

        amount = Math.Round(amount, 2, MidpointRounding.AwayFromZero);
        if (amount <= 0m)
        {
            (bool cancelOk, string cancelMsg) = await CancelSourceEntriesAsync(
                companyNetworkId, sourceType, sourceId, ct);
            return cancelOk ? (true, "لا مبلغ للترحيل.") : (false, cancelMsg);
        }

        await EnsureDefaultChartOfAccountsAsync(companyNetworkId, ct);

        Dictionary<string, int> accountIds = await _context.ChartOfAccounts
            .AsNoTracking()
            .Where(a => a.CompanyNetworkId == companyNetworkId && a.IsActive)
            .ToDictionaryAsync(a => a.Code, a => a.Id, ct);

        if (!accountIds.TryGetValue(debitAccountCode, out int debitAccountId)
            || !accountIds.TryGetValue(creditAccountCode, out int creditAccountId))
        {
            return (false, "تعذر العثور على حسابات القيد الافتراضية.");
        }

        PricingCurrency normalizedCurrency = CashBoxHelper.NormalizeOperatingCurrency(currency);
        List<JournalEntry> posted = await _context.JournalEntries
            .Include(e => e.Lines)
            .Where(e => e.CompanyNetworkId == companyNetworkId
                && e.SourceType == sourceType
                && e.SourceId == sourceId
                && e.Status == JournalEntryStatus.Posted)
            .ToListAsync(ct);

        JournalEntry? match = posted.FirstOrDefault(entry =>
            MatchesPostedLines(entry, debitAccountId, creditAccountId, amount, normalizedCurrency));

        bool changed = false;
        foreach (JournalEntry extra in posted.Where(entry => !ReferenceEquals(entry, match)))
        {
            extra.Status = JournalEntryStatus.Cancelled;
            changed = true;
        }

        if (match != null)
        {
            if (changed)
            {
                await _context.SaveChangesAsync(ct);
            }

            return (true, "القيد مرحّل مسبقاً.");
        }

        JournalEntry entry = new()
        {
            CompanyNetworkId = companyNetworkId,
            EntryDate = entryDate,
            Description = Trim(description, 500),
            ReferenceNumber = string.IsNullOrWhiteSpace(referenceNumber) ? null : Trim(referenceNumber, 50),
            SourceType = sourceType,
            SourceId = sourceId,
            Status = JournalEntryStatus.Posted,
            Currency = normalizedCurrency,
            CreatedByUserId = string.IsNullOrWhiteSpace(userId) ? null : userId,
            PostedByUserId = string.IsNullOrWhiteSpace(userId) ? null : userId,
            CreatedAt = DateTime.UtcNow,
            PostedAt = DateTime.UtcNow,
            Lines =
            [
                new JournalEntryLine
                {
                    ChartOfAccountId = debitAccountId,
                    Debit = amount,
                    Credit = 0m,
                    LineDescription = Trim(description, 250)
                },
                new JournalEntryLine
                {
                    ChartOfAccountId = creditAccountId,
                    Debit = 0m,
                    Credit = amount,
                    LineDescription = Trim(description, 250)
                }
            ]
        };

        _context.JournalEntries.Add(entry);
        await _context.SaveChangesAsync(ct);
        return (true, "تم ترحيل القيد.");
    }

    public async Task<(bool Success, string Message)> CancelSourceEntriesAsync(
        int companyNetworkId,
        JournalSourceType sourceType,
        int sourceId,
        CancellationToken ct = default)
    {
        if (sourceType == JournalSourceType.None || sourceId <= 0)
        {
            return (true, string.Empty);
        }

        List<JournalEntry> posted = await _context.JournalEntries
            .Where(e => e.CompanyNetworkId == companyNetworkId
                && e.SourceType == sourceType
                && e.SourceId == sourceId
                && e.Status == JournalEntryStatus.Posted)
            .ToListAsync(ct);

        if (posted.Count == 0)
        {
            return (true, string.Empty);
        }

        foreach (JournalEntry entry in posted)
        {
            (bool periodOpen, string periodMsg) = await _periodCloses.EnsurePeriodOpenAsync(
                companyNetworkId, entry.EntryDate, ct);
            if (!periodOpen)
            {
                return (false, periodMsg);
            }

            entry.Status = JournalEntryStatus.Cancelled;
        }

        await _context.SaveChangesAsync(ct);
        return (true, string.Empty);
    }

    public async Task<bool> HasPostedSourceAsync(
        int companyNetworkId,
        JournalSourceType sourceType,
        int sourceId,
        CancellationToken ct = default)
    {
        if (sourceType == JournalSourceType.None || sourceId <= 0)
        {
            return false;
        }

        return await _context.JournalEntries.AsNoTracking()
            .AnyAsync(e => e.CompanyNetworkId == companyNetworkId
                && e.SourceType == sourceType
                && e.SourceId == sourceId
                && e.Status == JournalEntryStatus.Posted, ct);
    }

    /// <summary>
    /// قيد دفتر مال يزامن الصندوق: دخل = Dr نقد / Cr إيراد خدمات؛ مصروف = Dr مصروف مشتريات / Cr نقد.
    /// </summary>
    public Task<(bool Success, string Message)> SyncMoneyDiaryCashJournalAsync(
        int companyNetworkId,
        int moneyDiaryEntryId,
        DateTime entryDate,
        string description,
        PricingCurrency currency,
        decimal amount,
        bool isIncome,
        string userId,
        CancellationToken ct = default)
    {
        string debit = isIncome ? CashAccountCode : PurchaseExpenseAccountCode;
        string credit = isIncome ? ServiceRevenueAccountCode : CashAccountCode;
        return SyncPostedSourceEntryAsync(
            companyNetworkId,
            JournalSourceType.MoneyDiary,
            moneyDiaryEntryId,
            entryDate,
            description,
            $"DIARY-{moneyDiaryEntryId}",
            currency,
            amount,
            debit,
            credit,
            userId,
            ct);
    }

    /// <summary>قيد تسوية مخزون (جرد/تعديل يدوي). الكمية الموجبة = زيادة مخزون.</summary>
    public Task<(bool Success, string Message)> SyncWarehouseAdjustmentAsync(
        int companyNetworkId,
        int movementOrStocktakeLineId,
        DateTime entryDate,
        string description,
        PricingCurrency currency,
        decimal amount,
        bool inventoryIncrease,
        string userId,
        CancellationToken ct = default)
    {
        string debit = inventoryIncrease ? InventoryAccountCode : InventoryAdjustmentAccountCode;
        string credit = inventoryIncrease ? InventoryAdjustmentAccountCode : InventoryAccountCode;
        return SyncPostedSourceEntryAsync(
            companyNetworkId,
            JournalSourceType.WarehouseAdjustment,
            movementOrStocktakeLineId,
            entryDate,
            description,
            $"WADJ-{movementOrStocktakeLineId}",
            currency,
            amount,
            debit,
            credit,
            userId,
            ct);
    }

    private static List<ChartOfAccount> BuildDefaultAccounts(int companyNetworkId) =>
    [
        new() { CompanyNetworkId = companyNetworkId, Code = CashAccountCode, Name = "الصندوق", AccountType = ChartOfAccountType.Asset },
        new() { CompanyNetworkId = companyNetworkId, Code = AccountsReceivableAccountCode, Name = "ذمم مدينة", AccountType = ChartOfAccountType.Asset },
        new() { CompanyNetworkId = companyNetworkId, Code = InventoryAccountCode, Name = "المخزون", AccountType = ChartOfAccountType.Asset },
        new() { CompanyNetworkId = companyNetworkId, Code = WalletAccountCode, Name = "رصيد محفظة الشركة", AccountType = ChartOfAccountType.Asset },
        new() { CompanyNetworkId = companyNetworkId, Code = AccountsPayableAccountCode, Name = "ذمم دائنة", AccountType = ChartOfAccountType.Liability },
        new() { CompanyNetworkId = companyNetworkId, Code = CapitalAccountCode, Name = "رأس المال", AccountType = ChartOfAccountType.Equity },
        new() { CompanyNetworkId = companyNetworkId, Code = SalesRevenueAccountCode, Name = "إيرادات المبيعات", AccountType = ChartOfAccountType.Revenue },
        new() { CompanyNetworkId = companyNetworkId, Code = ServiceRevenueAccountCode, Name = "إيرادات الخدمات", AccountType = ChartOfAccountType.Revenue },
        new() { CompanyNetworkId = companyNetworkId, Code = "5000", Name = "مصروفات التشغيل", AccountType = ChartOfAccountType.Expense },
        new() { CompanyNetworkId = companyNetworkId, Code = SalaryExpenseAccountCode, Name = "رواتب وأجور", AccountType = ChartOfAccountType.Expense },
        new() { CompanyNetworkId = companyNetworkId, Code = PurchaseExpenseAccountCode, Name = "مصروفات المشتريات", AccountType = ChartOfAccountType.Expense },
        new() { CompanyNetworkId = companyNetworkId, Code = CogsAccountCode, Name = "تكلفة البضاعة المباعة", AccountType = ChartOfAccountType.Expense },
        new() { CompanyNetworkId = companyNetworkId, Code = InventoryAdjustmentAccountCode, Name = "فروقات الجرد / تسوية المخزون", AccountType = ChartOfAccountType.Expense },
        new() { CompanyNetworkId = companyNetworkId, Code = CommissionExpenseAccountCode, Name = "عمولات التحصيل", AccountType = ChartOfAccountType.Expense },
        new() { CompanyNetworkId = companyNetworkId, Code = ZakatExpenseAccountCode, Name = "مصروف الزكاة", AccountType = ChartOfAccountType.Expense },
        new() { CompanyNetworkId = companyNetworkId, Code = ZakatPayableAccountCode, Name = "مخصص الزكاة المستحقة", AccountType = ChartOfAccountType.Liability },
    ];

    private static bool MatchesPostedLines(
        JournalEntry entry,
        int debitAccountId,
        int creditAccountId,
        decimal amount,
        PricingCurrency currency)
    {
        if (entry.Currency != currency || entry.Lines.Count != 2)
        {
            return false;
        }

        bool debit = entry.Lines.Any(line =>
            line.ChartOfAccountId == debitAccountId && line.Debit == amount && line.Credit == 0m);
        bool credit = entry.Lines.Any(line =>
            line.ChartOfAccountId == creditAccountId && line.Credit == amount && line.Debit == 0m);
        return debit && credit;
    }

    private static string Trim(string value, int max) =>
        value.Length <= max ? value : value[..max];

    public async Task<(bool Success, string Message)> PostJournalEntryAsync(
        int entryId,
        int companyNetworkId,
        string postedByUserId,
        CancellationToken ct = default)
    {
        JournalEntry? entry = await _context.JournalEntries
            .Include(e => e.Lines)
            .FirstOrDefaultAsync(e => e.Id == entryId && e.CompanyNetworkId == companyNetworkId, ct);

        if (entry == null)
        {
            return (false, "القيد غير موجود.");
        }

        if (entry.Status != JournalEntryStatus.Draft)
        {
            return (false, "لا يمكن ترحيل هذا القيد.");
        }

        (bool periodOpen, string periodMsg) = await _periodCloses.EnsurePeriodOpenAsync(
            companyNetworkId, entry.EntryDate, ct);
        if (!periodOpen)
        {
            return (false, periodMsg);
        }

        if (entry.Lines.Count < 2)
        {
            return (false, "يجب أن يحتوي القيد على سطرين على الأقل.");
        }

        decimal totalDebit = entry.Lines.Sum(l => l.Debit);
        decimal totalCredit = entry.Lines.Sum(l => l.Credit);
        if (totalDebit != totalCredit || totalDebit <= 0)
        {
            return (false, "يجب أن يتساوى مجموع المدين مع مجموع الدائن.");
        }

        entry.Status = JournalEntryStatus.Posted;
        entry.PostedByUserId = postedByUserId;
        entry.PostedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync(ct);

        return (true, "تم ترحيل القيد بنجاح.");
    }
}
