using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Models.Business;

namespace RadaTik.Services;

public sealed class MaterialInvoiceAccountingResult
{
    public bool Success { get; init; }
    public string? ErrorMessage { get; init; }

    public static MaterialInvoiceAccountingResult Ok() => new() { Success = true };
    public static MaterialInvoiceAccountingResult Fail(string message) => new() { Success = false, ErrorMessage = message };
}

/// <summary>
/// ترحيل فواتير المواد: استحقاق مخزون/ذمم + تسوية دفع + دفتر مالي + صندوق/محفظة.
/// الدفع من المحفظة يرحّل حساب المحفظة (1300) دون الصندوق.
/// </summary>
public sealed class MaterialInvoiceAccountingService(
    ApplicationDbContext context,
    ICompanyAccountingService accounting)
{
    private readonly ApplicationDbContext _context = context;
    private readonly ICompanyAccountingService _ledger = accounting;

    public async Task<MaterialInvoiceAccountingResult> SyncPurchasePaymentAsync(
      MaterialPurchaseInvoice invoice,
      string userId,
      bool isPaid,
      bool linkWallet,
      CancellationToken ct = default)
    {
        if (!isPaid)
        {
            await ClearPurchaseCashAndDiaryAsync(invoice, userId, ct);
            return await SyncPurchaseJournalAsync(invoice, userId, isPaid: false, linkWallet: false, ct);
        }

        if (!linkWallet && !invoice.MoneyDiaryEntryId.HasValue)
        {
            MaterialInvoiceAccountingResult diary = await CreatePurchaseDiaryAsync(invoice, userId, ct);
            if (!diary.Success)
            {
                return diary;
            }
        }

        if (linkWallet && invoice.MoneyDiaryEntryId.HasValue)
        {
            await ClearPurchaseDiaryOnlyAsync(invoice, userId, ct);
        }

        if (!linkWallet && !invoice.CashBoxWithdrawalId.HasValue)
        {
            MaterialInvoiceAccountingResult cash = await CreatePurchaseCashWithdrawalAsync(invoice, userId, ct);
            if (!cash.Success)
            {
                return cash;
            }
        }

        if (linkWallet && invoice.CashBoxWithdrawalId.HasValue)
        {
            await ClearPurchaseCashAsync(invoice, userId, ct);
        }

        return await SyncPurchaseJournalAsync(invoice, userId, isPaid: true, linkWallet, ct);
    }

    public async Task<MaterialInvoiceAccountingResult> SyncSalesPaymentAsync(
      MaterialSalesInvoice invoice,
      string userId,
      bool isPaid,
      bool linkWallet,
      CancellationToken ct = default)
    {
        if (!isPaid)
        {
            await ClearSalesCashAndDiaryAsync(invoice, userId, ct);
            MaterialInvoiceAccountingResult unpaid = await SyncSalesJournalAsync(
                invoice, userId, isPaid: false, linkWallet: false, ct);
            if (!unpaid.Success)
            {
                return unpaid;
            }

            return await SyncSalesCogsJournalAsync(invoice, userId, ct);
        }

        if (!linkWallet && !invoice.MoneyDiaryEntryId.HasValue)
        {
            MaterialInvoiceAccountingResult diary = await CreateSalesDiaryAsync(invoice, userId, ct);
            if (!diary.Success)
            {
                return diary;
            }
        }

        if (linkWallet && invoice.MoneyDiaryEntryId.HasValue)
        {
            await ClearSalesDiaryOnlyAsync(invoice, userId, ct);
        }

        if (!linkWallet && !invoice.CashBoxDepositId.HasValue)
        {
            MaterialInvoiceAccountingResult cash = await CreateSalesCashDepositAsync(invoice, userId, ct);
            if (!cash.Success)
            {
                return cash;
            }
        }

        if (linkWallet && invoice.CashBoxDepositId.HasValue)
        {
            await ClearSalesCashAsync(invoice, userId, ct);
        }

        MaterialInvoiceAccountingResult paid = await SyncSalesJournalAsync(
            invoice, userId, isPaid: true, linkWallet, ct);
        if (!paid.Success)
        {
            return paid;
        }

        return await SyncSalesCogsJournalAsync(invoice, userId, ct);
    }

    public async Task<MaterialInvoiceAccountingResult> ReversePurchasePaymentAsync(
      MaterialPurchaseInvoice invoice,
      string userId,
      CancellationToken ct = default)
    {
        try
        {
            await ClearPurchasePaymentAsync(invoice, userId, ct);
            return MaterialInvoiceAccountingResult.Ok();
        }
        catch (InvalidOperationException ex)
        {
            return MaterialInvoiceAccountingResult.Fail(ex.Message);
        }
    }

    public async Task<MaterialInvoiceAccountingResult> ReverseSalesPaymentAsync(
      MaterialSalesInvoice invoice,
      string userId,
      CancellationToken ct = default)
    {
        try
        {
            await ClearSalesPaymentAsync(invoice, userId, ct);
            return MaterialInvoiceAccountingResult.Ok();
        }
        catch (InvalidOperationException ex)
        {
            return MaterialInvoiceAccountingResult.Fail(ex.Message);
        }
    }

    private async Task<MaterialInvoiceAccountingResult> CreatePurchaseDiaryAsync(
      MaterialPurchaseInvoice invoice,
      string userId,
      CancellationToken ct)
    {
        MoneyDiaryEntry entry = new()
        {
            CompanyNetworkId = invoice.CompanyNetworkId,
            EntryType = MoneyDiaryEntryType.Expense,
            CategoryKey = "expense_purchase",
            Amount = invoice.TotalAmount,
            Currency = CashBoxHelper.NormalizeOperatingCurrency(invoice.Currency),
            EntryDate = invoice.InvoiceDate.Date,
            Description = $"فاتورة شراء مواد #{invoice.Id}" + (string.IsNullOrWhiteSpace(invoice.SupplierName) ? "" : $" — {invoice.SupplierName}"),
            CreatedByUserId = userId,
            MaterialPurchaseInvoiceId = invoice.Id
        };
        _context.MoneyDiaryEntries.Add(entry);
        await _context.SaveChangesAsync(ct);
        invoice.MoneyDiaryEntryId = entry.Id;
        await _context.SaveChangesAsync(ct);
        return MaterialInvoiceAccountingResult.Ok();
    }

    private async Task<MaterialInvoiceAccountingResult> CreateSalesDiaryAsync(
      MaterialSalesInvoice invoice,
      string userId,
      CancellationToken ct)
    {
        MoneyDiaryEntry entry = new()
        {
            CompanyNetworkId = invoice.CompanyNetworkId,
            EntryType = MoneyDiaryEntryType.Income,
            CategoryKey = "income_equipment_sale",
            Amount = invoice.TotalAmount,
            Currency = CashBoxHelper.NormalizeOperatingCurrency(invoice.Currency),
            EntryDate = invoice.InvoiceDate.Date,
            Description = $"فاتورة بيع مواد #{invoice.Id}" + (string.IsNullOrWhiteSpace(invoice.CustomerName) ? "" : $" — {invoice.CustomerName}"),
            CreatedByUserId = userId,
            MaterialSalesInvoiceId = invoice.Id
        };
        _context.MoneyDiaryEntries.Add(entry);
        await _context.SaveChangesAsync(ct);
        invoice.MoneyDiaryEntryId = entry.Id;
        await _context.SaveChangesAsync(ct);
        return MaterialInvoiceAccountingResult.Ok();
    }

    private async Task<MaterialInvoiceAccountingResult> CreatePurchaseCashWithdrawalAsync(
      MaterialPurchaseInvoice invoice,
      string userId,
      CancellationToken ct)
    {
        CashBox? box = await CashBoxHelper.GetOrCreateCashBoxAsync(
          _context, CashBoxOwnerType.Network, invoice.CompanyNetworkId);
        if (box == null)
        {
            return MaterialInvoiceAccountingResult.Fail("تعذر الوصول للصندوق النقدي.");
        }

        PricingCurrency currency = CashBoxHelper.NormalizeOperatingCurrency(invoice.Currency);
        if (!CashBoxHelper.HasSufficientBalance(box, currency, invoice.TotalAmount))
        {
            return MaterialInvoiceAccountingResult.Fail(
              CashBoxHelper.FormatInsufficientBalanceMessage(box, currency, invoice.TotalAmount) +
              $" (فاتورة شراء #{invoice.Id}).");
        }

        decimal before = CashBoxHelper.GetBalance(box, currency);
        CashBoxHelper.ApplyDelta(box, currency, -invoice.TotalAmount);

        CashBoxWithdrawal w = new()
        {
            CashBoxId = box.Id,
            Amount = invoice.TotalAmount,
            Currency = currency,
            WithdrawnAt = invoice.PaidAt ?? invoice.InvoiceDate,
            WithdrawnByUserId = userId,
            Notes = $"دفع فاتورة شراء مواد #{invoice.Id}",
            BalanceBefore = before,
            BalanceAfter = CashBoxHelper.GetBalance(box, currency),
            MaterialPurchaseInvoiceId = invoice.Id
        };
        _context.CashBoxWithdrawals.Add(w);
        await _context.SaveChangesAsync(ct);
        invoice.CashBoxWithdrawalId = w.Id;
        await _context.SaveChangesAsync(ct);
        return MaterialInvoiceAccountingResult.Ok();
    }

    private async Task<MaterialInvoiceAccountingResult> CreateSalesCashDepositAsync(
      MaterialSalesInvoice invoice,
      string userId,
      CancellationToken ct)
    {
        CashBox? box = await CashBoxHelper.GetOrCreateCashBoxAsync(
          _context, CashBoxOwnerType.Network, invoice.CompanyNetworkId);
        if (box == null)
        {
            return MaterialInvoiceAccountingResult.Fail("تعذر الوصول للصندوق النقدي.");
        }

        PricingCurrency currency = CashBoxHelper.NormalizeOperatingCurrency(invoice.Currency);
        decimal before = CashBoxHelper.GetBalance(box, currency);
        CashBoxHelper.ApplyDelta(box, currency, invoice.TotalAmount);

        CashBoxDeposit d = new()
        {
            CashBoxId = box.Id,
            Amount = invoice.TotalAmount,
            Currency = currency,
            DepositedAt = invoice.PaidAt ?? invoice.InvoiceDate,
            DepositedByUserId = userId,
            Notes = $"تحصيل فاتورة بيع مواد #{invoice.Id}",
            BalanceBefore = before,
            BalanceAfter = CashBoxHelper.GetBalance(box, currency),
            MaterialSalesInvoiceId = invoice.Id
        };
        _context.CashBoxDeposits.Add(d);
        await _context.SaveChangesAsync(ct);
        invoice.CashBoxDepositId = d.Id;
        await _context.SaveChangesAsync(ct);
        return MaterialInvoiceAccountingResult.Ok();
    }

    private async Task VoidDiaryAsync(int? diaryId, string userId, CancellationToken ct)
    {
        if (!diaryId.HasValue)
        {
            return;
        }

        MoneyDiaryEntry? entry = await _context.MoneyDiaryEntries
          .FirstOrDefaultAsync(e => e.Id == diaryId.Value, ct);
        if (entry == null || entry.IsVoided)
        {
            return;
        }

        entry.IsVoided = true;
        entry.VoidedAtUtc = DateTime.UtcNow;
        entry.VoidedByUserId = userId;
        await _context.SaveChangesAsync(ct);
    }

    private async Task ClearPurchaseDiaryOnlyAsync(MaterialPurchaseInvoice invoice, string userId, CancellationToken ct)
    {
        await VoidDiaryAsync(invoice.MoneyDiaryEntryId, userId, ct);
        invoice.MoneyDiaryEntryId = null;
        await _context.SaveChangesAsync(ct);
    }

    private async Task ClearSalesDiaryOnlyAsync(MaterialSalesInvoice invoice, string userId, CancellationToken ct)
    {
        await VoidDiaryAsync(invoice.MoneyDiaryEntryId, userId, ct);
        invoice.MoneyDiaryEntryId = null;
        await _context.SaveChangesAsync(ct);
    }

    private async Task ClearPurchaseCashAndDiaryAsync(
      MaterialPurchaseInvoice invoice,
      string userId,
      CancellationToken ct)
    {
        await ClearPurchaseCashAsync(invoice, userId, ct);
        await ClearPurchaseDiaryOnlyAsync(invoice, userId, ct);
    }

    private async Task ClearSalesCashAndDiaryAsync(
      MaterialSalesInvoice invoice,
      string userId,
      CancellationToken ct)
    {
        await ClearSalesCashAsync(invoice, userId, ct);
        await ClearSalesDiaryOnlyAsync(invoice, userId, ct);
    }

    private async Task<MaterialInvoiceAccountingResult?> TryCancelAsync(
        int companyNetworkId,
        JournalSourceType sourceType,
        int sourceId,
        CancellationToken ct)
    {
        (bool ok, string msg) = await _ledger.CancelSourceEntriesAsync(
            companyNetworkId, sourceType, sourceId, ct);
        return ok ? null : MaterialInvoiceAccountingResult.Fail(msg);
    }

    private async Task ClearPurchasePaymentAsync(
      MaterialPurchaseInvoice invoice,
      string userId,
      CancellationToken ct)
    {
        await ClearPurchaseCashAndDiaryAsync(invoice, userId, ct);
        MaterialInvoiceAccountingResult? err =
            await TryCancelAsync(invoice.CompanyNetworkId, JournalSourceType.MaterialPurchase, invoice.Id, ct)
            ?? await TryCancelAsync(invoice.CompanyNetworkId, JournalSourceType.MaterialPurchaseAccrual, invoice.Id, ct)
            ?? await TryCancelAsync(invoice.CompanyNetworkId, JournalSourceType.MaterialPurchasePayment, invoice.Id, ct);
        if (err != null)
        {
            throw new InvalidOperationException(err.ErrorMessage);
        }
    }

    private async Task ClearSalesPaymentAsync(
      MaterialSalesInvoice invoice,
      string userId,
      CancellationToken ct)
    {
        await ClearSalesCashAndDiaryAsync(invoice, userId, ct);
        MaterialInvoiceAccountingResult? err =
            await TryCancelAsync(invoice.CompanyNetworkId, JournalSourceType.MaterialSales, invoice.Id, ct)
            ?? await TryCancelAsync(invoice.CompanyNetworkId, JournalSourceType.MaterialSalesAccrual, invoice.Id, ct)
            ?? await TryCancelAsync(invoice.CompanyNetworkId, JournalSourceType.MaterialSalesPayment, invoice.Id, ct)
            ?? await TryCancelAsync(invoice.CompanyNetworkId, JournalSourceType.MaterialSalesCogs, invoice.Id, ct);
        if (err != null)
        {
            throw new InvalidOperationException(err.ErrorMessage);
        }
    }

    private async Task<MaterialInvoiceAccountingResult> SyncPurchaseJournalAsync(
        MaterialPurchaseInvoice invoice,
        string userId,
        bool isPaid,
        bool linkWallet,
        CancellationToken ct)
    {
        string description = $"فاتورة شراء مواد #{invoice.Id}"
            + (string.IsNullOrWhiteSpace(invoice.SupplierName) ? "" : $" — {invoice.SupplierName}");
        string creditCashOrWallet = linkWallet
            ? CompanyAccountingService.WalletAccountCode
            : CompanyAccountingService.CashAccountCode;

        if (!isPaid)
        {
            return await TryCancelAsync(invoice.CompanyNetworkId, JournalSourceType.MaterialPurchase, invoice.Id, ct)
                ?? await TryCancelAsync(invoice.CompanyNetworkId, JournalSourceType.MaterialPurchasePayment, invoice.Id, ct)
                ?? await SyncAccrualPurchaseAsync(invoice, userId, description, ct);
        }

        bool hasAccrual = await _ledger.HasPostedSourceAsync(
            invoice.CompanyNetworkId, JournalSourceType.MaterialPurchaseAccrual, invoice.Id, ct);

        // استحقاق سابق → تسوية ذمم دون إعادة ترحيل المخزون
        if (hasAccrual)
        {
            MaterialInvoiceAccountingResult accrual = await SyncAccrualPurchaseAsync(
                invoice, userId, description, ct);
            if (!accrual.Success)
            {
                return accrual;
            }

            MaterialInvoiceAccountingResult? cancelLegacy = await TryCancelAsync(
                invoice.CompanyNetworkId, JournalSourceType.MaterialPurchase, invoice.Id, ct);
            if (cancelLegacy != null)
            {
                return cancelLegacy;
            }

            (bool payOk, string payMsg) = await _ledger.SyncPostedSourceEntryAsync(
                invoice.CompanyNetworkId,
                JournalSourceType.MaterialPurchasePayment,
                invoice.Id,
                invoice.PaidAt ?? invoice.InvoiceDate,
                description + " (تسوية دفع)",
                $"PUR-PAY-{invoice.Id}",
                invoice.Currency,
                invoice.TotalAmount,
                CompanyAccountingService.AccountsPayableAccountCode,
                creditCashOrWallet,
                userId,
                ct);
            return payOk
                ? MaterialInvoiceAccountingResult.Ok()
                : MaterialInvoiceAccountingResult.Fail(payMsg);
        }

        // مدفوعة من الإنشاء: قيد موحّد مخزون/نقد (توافق مع المسار السابق)
        return await TryCancelAsync(invoice.CompanyNetworkId, JournalSourceType.MaterialPurchaseAccrual, invoice.Id, ct)
            ?? await TryCancelAsync(invoice.CompanyNetworkId, JournalSourceType.MaterialPurchasePayment, invoice.Id, ct)
            ?? await SyncLegacyPaidPurchaseAsync(invoice, userId, description, creditCashOrWallet, ct);
    }

    private async Task<MaterialInvoiceAccountingResult> SyncAccrualPurchaseAsync(
        MaterialPurchaseInvoice invoice,
        string userId,
        string description,
        CancellationToken ct)
    {
        (bool accrualOk, string accrualMsg) = await _ledger.SyncPostedSourceEntryAsync(
            invoice.CompanyNetworkId,
            JournalSourceType.MaterialPurchaseAccrual,
            invoice.Id,
            invoice.InvoiceDate,
            description + " (استحقاق)",
            $"PUR-AR-{invoice.Id}",
            invoice.Currency,
            invoice.TotalAmount,
            CompanyAccountingService.InventoryAccountCode,
            CompanyAccountingService.AccountsPayableAccountCode,
            userId,
            ct);
        return accrualOk
            ? MaterialInvoiceAccountingResult.Ok()
            : MaterialInvoiceAccountingResult.Fail(accrualMsg);
    }

    private async Task<MaterialInvoiceAccountingResult> SyncLegacyPaidPurchaseAsync(
        MaterialPurchaseInvoice invoice,
        string userId,
        string description,
        string creditCashOrWallet,
        CancellationToken ct)
    {
        (bool success, string message) = await _ledger.SyncPostedSourceEntryAsync(
            invoice.CompanyNetworkId,
            JournalSourceType.MaterialPurchase,
            invoice.Id,
            invoice.PaidAt ?? invoice.InvoiceDate,
            description,
            $"PUR-{invoice.Id}",
            invoice.Currency,
            invoice.TotalAmount,
            CompanyAccountingService.InventoryAccountCode,
            creditCashOrWallet,
            userId,
            ct);
        return success
            ? MaterialInvoiceAccountingResult.Ok()
            : MaterialInvoiceAccountingResult.Fail(message);
    }

    private async Task<MaterialInvoiceAccountingResult> SyncSalesJournalAsync(
        MaterialSalesInvoice invoice,
        string userId,
        bool isPaid,
        bool linkWallet,
        CancellationToken ct)
    {
        string description = $"فاتورة بيع مواد #{invoice.Id}"
            + (string.IsNullOrWhiteSpace(invoice.CustomerName) ? "" : $" — {invoice.CustomerName}");
        string debitCashOrWallet = linkWallet
            ? CompanyAccountingService.WalletAccountCode
            : CompanyAccountingService.CashAccountCode;

        if (!isPaid)
        {
            return await TryCancelAsync(invoice.CompanyNetworkId, JournalSourceType.MaterialSales, invoice.Id, ct)
                ?? await TryCancelAsync(invoice.CompanyNetworkId, JournalSourceType.MaterialSalesPayment, invoice.Id, ct)
                ?? await SyncAccrualSalesAsync(invoice, userId, description, ct);
        }

        bool hasAccrual = await _ledger.HasPostedSourceAsync(
            invoice.CompanyNetworkId, JournalSourceType.MaterialSalesAccrual, invoice.Id, ct);

        if (hasAccrual)
        {
            MaterialInvoiceAccountingResult accrual = await SyncAccrualSalesAsync(
                invoice, userId, description, ct);
            if (!accrual.Success)
            {
                return accrual;
            }

            MaterialInvoiceAccountingResult? cancelLegacy = await TryCancelAsync(
                invoice.CompanyNetworkId, JournalSourceType.MaterialSales, invoice.Id, ct);
            if (cancelLegacy != null)
            {
                return cancelLegacy;
            }

            (bool payOk, string payMsg) = await _ledger.SyncPostedSourceEntryAsync(
                invoice.CompanyNetworkId,
                JournalSourceType.MaterialSalesPayment,
                invoice.Id,
                invoice.PaidAt ?? invoice.InvoiceDate,
                description + " (تحصيل)",
                $"SAL-PAY-{invoice.Id}",
                invoice.Currency,
                invoice.TotalAmount,
                debitCashOrWallet,
                CompanyAccountingService.AccountsReceivableAccountCode,
                userId,
                ct);
            return payOk
                ? MaterialInvoiceAccountingResult.Ok()
                : MaterialInvoiceAccountingResult.Fail(payMsg);
        }

        return await TryCancelAsync(invoice.CompanyNetworkId, JournalSourceType.MaterialSalesAccrual, invoice.Id, ct)
            ?? await TryCancelAsync(invoice.CompanyNetworkId, JournalSourceType.MaterialSalesPayment, invoice.Id, ct)
            ?? await SyncLegacyPaidSalesAsync(invoice, userId, description, debitCashOrWallet, ct);
    }

    private async Task<MaterialInvoiceAccountingResult> SyncAccrualSalesAsync(
        MaterialSalesInvoice invoice,
        string userId,
        string description,
        CancellationToken ct)
    {
        (bool accrualOk, string accrualMsg) = await _ledger.SyncPostedSourceEntryAsync(
            invoice.CompanyNetworkId,
            JournalSourceType.MaterialSalesAccrual,
            invoice.Id,
            invoice.InvoiceDate,
            description + " (استحقاق)",
            $"SAL-AR-{invoice.Id}",
            invoice.Currency,
            invoice.TotalAmount,
            CompanyAccountingService.AccountsReceivableAccountCode,
            CompanyAccountingService.SalesRevenueAccountCode,
            userId,
            ct);
        return accrualOk
            ? MaterialInvoiceAccountingResult.Ok()
            : MaterialInvoiceAccountingResult.Fail(accrualMsg);
    }

    private async Task<MaterialInvoiceAccountingResult> SyncLegacyPaidSalesAsync(
        MaterialSalesInvoice invoice,
        string userId,
        string description,
        string debitCashOrWallet,
        CancellationToken ct)
    {
        (bool success, string message) = await _ledger.SyncPostedSourceEntryAsync(
            invoice.CompanyNetworkId,
            JournalSourceType.MaterialSales,
            invoice.Id,
            invoice.PaidAt ?? invoice.InvoiceDate,
            description,
            $"SAL-{invoice.Id}",
            invoice.Currency,
            invoice.TotalAmount,
            debitCashOrWallet,
            CompanyAccountingService.SalesRevenueAccountCode,
            userId,
            ct);
        return success
            ? MaterialInvoiceAccountingResult.Ok()
            : MaterialInvoiceAccountingResult.Fail(message);
    }

    private async Task<MaterialInvoiceAccountingResult> SyncSalesCogsJournalAsync(
        MaterialSalesInvoice invoice,
        string userId,
        CancellationToken ct)
    {
        var lines = await (
            from line in _context.MaterialSalesInvoiceLines.AsNoTracking()
            join item in _context.WarehouseItems.AsNoTracking()
                on line.WarehouseItemId equals item.Id
            where line.MaterialSalesInvoiceId == invoice.Id
            select new
            {
                line.Quantity,
                line.UnitCost,
                item.PurchaseCurrency
            }).ToListAsync(ct);

        var costing = lines
            .Where(line => line.UnitCost > 0m)
            .Select(line => new
            {
                Amount = Math.Round(line.UnitCost * line.Quantity, 2, MidpointRounding.AwayFromZero),
                Currency = CashBoxHelper.NormalizeOperatingCurrency(
                    line.PurchaseCurrency ?? invoice.Currency)
            })
            .ToList();

        decimal cogs = costing.Sum(x => x.Amount);
        if (cogs <= 0m)
        {
            return await TryCancelAsync(
                invoice.CompanyNetworkId, JournalSourceType.MaterialSalesCogs, invoice.Id, ct)
                ?? MaterialInvoiceAccountingResult.Ok();
        }

        List<PricingCurrency> currencies = costing.Select(x => x.Currency).Distinct().ToList();
        if (currencies.Count > 1)
        {
            return MaterialInvoiceAccountingResult.Fail(
                "لا يمكن ترحيل تكلفة بضاعة بعملات شراء مختلفة على نفس فاتورة البيع. افصل الأصناف أو وحّد عملة التكلفة.");
        }

        PricingCurrency cogsCurrency = currencies[0];
        string description = $"تكلفة بضاعة مباعة — فاتورة بيع #{invoice.Id}";
        (bool success, string message) = await _ledger.SyncPostedSourceEntryAsync(
            invoice.CompanyNetworkId,
            JournalSourceType.MaterialSalesCogs,
            invoice.Id,
            invoice.PaidAt ?? invoice.InvoiceDate,
            description,
            $"COGS-{invoice.Id}",
            cogsCurrency,
            cogs,
            CompanyAccountingService.CogsAccountCode,
            CompanyAccountingService.InventoryAccountCode,
            userId,
            ct);
        return success
            ? MaterialInvoiceAccountingResult.Ok()
            : MaterialInvoiceAccountingResult.Fail(message);
    }

    private async Task ClearPurchaseCashAsync(
      MaterialPurchaseInvoice invoice,
      string userId,
      CancellationToken ct)
    {
        if (!invoice.CashBoxWithdrawalId.HasValue)
        {
            return;
        }

        CashBoxWithdrawal? withdrawal = await _context.CashBoxWithdrawals
          .Include(w => w.CashBox)
          .FirstOrDefaultAsync(w => w.Id == invoice.CashBoxWithdrawalId.Value, ct);
        if (withdrawal?.CashBox != null)
        {
            PricingCurrency currency = CashBoxHelper.NormalizeOperatingCurrency(withdrawal.Currency);
            decimal before = CashBoxHelper.GetBalance(withdrawal.CashBox, currency);
            CashBoxHelper.ApplyDelta(withdrawal.CashBox, currency, withdrawal.Amount);

            _context.CashBoxDeposits.Add(new CashBoxDeposit
            {
                CashBoxId = withdrawal.CashBoxId,
                Amount = withdrawal.Amount,
                Currency = currency,
                DepositedAt = DateTime.Now,
                DepositedByUserId = userId,
                Notes = $"عكس سحب #{withdrawal.Id} — فاتورة شراء #{invoice.Id}",
                BalanceBefore = before,
                BalanceAfter = CashBoxHelper.GetBalance(withdrawal.CashBox, currency)
            });
            withdrawal.Notes = string.IsNullOrWhiteSpace(withdrawal.Notes)
                ? $"ملغى بعكس إيداع — فاتورة شراء #{invoice.Id}"
                : $"{withdrawal.Notes} | ملغى بعكس";
        }

        invoice.CashBoxWithdrawalId = null;
        await _context.SaveChangesAsync(ct);
    }

    private async Task ClearSalesCashAsync(
      MaterialSalesInvoice invoice,
      string userId,
      CancellationToken ct)
    {
        if (!invoice.CashBoxDepositId.HasValue)
        {
            return;
        }

        CashBoxDeposit? deposit = await _context.CashBoxDeposits
          .Include(d => d.CashBox)
          .FirstOrDefaultAsync(d => d.Id == invoice.CashBoxDepositId.Value, ct);
        if (deposit?.CashBox != null)
        {
            PricingCurrency currency = CashBoxHelper.NormalizeOperatingCurrency(deposit.Currency);
            if (!CashBoxHelper.HasSufficientBalance(deposit.CashBox, currency, deposit.Amount))
            {
                throw new InvalidOperationException(
                  CashBoxHelper.FormatInsufficientBalanceMessage(deposit.CashBox, currency, deposit.Amount) +
                  " (عكس تحصيل فاتورة البيع).");
            }

            decimal before = CashBoxHelper.GetBalance(deposit.CashBox, currency);
            CashBoxHelper.ApplyDelta(deposit.CashBox, currency, -deposit.Amount);

            _context.CashBoxWithdrawals.Add(new CashBoxWithdrawal
            {
                CashBoxId = deposit.CashBoxId,
                Amount = deposit.Amount,
                Currency = currency,
                WithdrawnAt = DateTime.Now,
                WithdrawnByUserId = userId,
                Notes = $"عكس إيداع #{deposit.Id} — فاتورة بيع #{invoice.Id}",
                BalanceBefore = before,
                BalanceAfter = CashBoxHelper.GetBalance(deposit.CashBox, currency)
            });
            deposit.Notes = string.IsNullOrWhiteSpace(deposit.Notes)
                ? $"ملغى بعكس سحب — فاتورة بيع #{invoice.Id}"
                : $"{deposit.Notes} | ملغى بعكس";
        }

        invoice.CashBoxDepositId = null;
        await _context.SaveChangesAsync(ct);
    }
}
