using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Models.Business;

namespace RadaTik.Services;

public sealed partial class WarehouseMaterialInvoiceService(
  ApplicationDbContext context,
  MaterialInvoiceWalletService walletService,
  MaterialInvoiceAccountingService accountingService,
  IWarehouseStockService warehouseStock,
  AccountingPeriodCloseService periodCloses,
  ICompanyAccountingService ledger,
  IWarehouseMaterialInvoiceLedgerService? invoiceLedger = null) : IWarehouseMaterialInvoiceService
{
    private readonly ApplicationDbContext _context = context;
    private readonly MaterialInvoiceWalletService _walletService = walletService;
    private readonly MaterialInvoiceAccountingService _accounting = accountingService;
    private readonly IWarehouseStockService _warehouseStock = warehouseStock;
    private readonly AccountingPeriodCloseService _periodCloses = periodCloses;
    private readonly ICompanyAccountingService _ledger = ledger;
    private readonly IWarehouseMaterialInvoiceLedgerService _invoiceLedger =
      invoiceLedger ?? new WarehouseMaterialInvoiceLedgerService();

    public async Task<MaterialInvoiceResult> CreatePurchaseInvoiceAsync(
      int companyNetworkId,
      string? userId,
      DateTime invoiceDate,
      string? supplierName,
      bool isPaid,
      bool linkWallet,
      string? notes,
      IReadOnlyList<MaterialInvoiceLineInput> lines,
      PricingCurrency? currency = null,
      int? erpSupplierId = null,
      CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MaterialInvoiceResult.Fail("يجب تسجيل الدخول.");
        }

        (bool periodOk, string periodMsg) = await _periodCloses.EnsurePeriodOpenAsync(
            companyNetworkId, invoiceDate, ct);
        if (!periodOk)
        {
            return MaterialInvoiceResult.Fail(periodMsg);
        }

        if (isPaid && !linkWallet)
        {
            MaterialInvoiceResult? cashChoice = await EvaluatePaidPurchaseCashBoxAsync(
              companyNetworkId, currency, lines, ct);
            if (cashChoice != null)
            {
                return cashChoice;
            }
        }

        await using IDbContextTransaction tx = await _context.Database.BeginTransactionAsync(ct);
        MaterialInvoiceResult build = await BuildAndSavePurchaseAsync(
          companyNetworkId, userId, invoiceDate, supplierName, isPaid, notes, lines, currency, erpSupplierId, ct);
        if (!build.Success || build.InvoiceId is not int invoiceId)
        {
            await tx.RollbackAsync(ct);
            return build;
        }

        if (isPaid && linkWallet)
        {
            MaterialPurchaseInvoice invoice = await _context.MaterialPurchaseInvoices
              .FirstAsync(i => i.Id == invoiceId, ct);
            MaterialInvoiceWalletResult wallet = await _walletService.ApplyPurchasePaymentAsync(
              companyNetworkId, invoiceId, invoice.TotalAmount, invoice.Currency, userId, ct);
            if (!wallet.Success)
            {
                await tx.RollbackAsync(ct);
                return MaterialInvoiceResult.Fail(wallet.ErrorMessage ?? "تعذر الخصم من المحفظة.");
            }

            if (wallet.WalletTransactionId.HasValue)
            {
                invoice.WalletTransactionId = wallet.WalletTransactionId;
                await _context.SaveChangesAsync(ct);
            }
        }

        MaterialPurchaseInvoice purchaseForLedger = await _context.MaterialPurchaseInvoices
          .FirstAsync(i => i.Id == invoiceId, ct);
        MaterialInvoiceAccountingResult purchaseAcc = await _accounting.SyncPurchasePaymentAsync(
          purchaseForLedger, userId, isPaid, linkWallet, ct);
        if (!purchaseAcc.Success)
        {
            await tx.RollbackAsync(ct);
            return MaterialInvoiceResult.Fail(purchaseAcc.ErrorMessage ?? "تعذر ربط الدفتر أو الصندوق.");
        }

        await tx.CommitAsync(ct);
        return build;
    }

    private async Task<MaterialInvoiceResult?> EvaluatePaidPurchaseCashBoxAsync(
      int companyNetworkId,
      PricingCurrency? currency,
      IReadOnlyList<MaterialInvoiceLineInput> lines,
      CancellationToken ct)
    {
        if (!WarehouseMaterialQuantityHelper.TryComputePurchaseTotal(lines, out decimal total))
        {
            return null;
        }

        Network? company = await _context.Networks.AsNoTracking()
          .FirstOrDefaultAsync(n => n.Id == companyNetworkId, ct);
        PricingCurrency invoiceCurrency = currency ?? company?.DefaultMaterialInvoiceCurrency ?? PricingCurrency.SYP_New;

        CashBox? box = await CashBoxHelper.GetOrCreateCashBoxAsync(
          _context, CashBoxOwnerType.Network, companyNetworkId);
        if (box == null || CashBoxHelper.HasSufficientBalance(box, invoiceCurrency, total))
        {
            return null;
        }

        decimal available = CashBoxHelper.GetBalance(box, invoiceCurrency);
        string message =
          "قيمة الفاتورة أكبر من رصيد الصندوق الحالي. " +
          CashBoxHelper.FormatInsufficientBalanceMessage(box, invoiceCurrency, total) +
          " اختر حفظ الفاتورة كغير مدفوعة أو إلغاء حفظها.";
        return MaterialInvoiceResult.NeedUnpaidOrCancel(message, total, available, invoiceCurrency);
    }

    public async Task<MaterialInvoiceResult> CreateSalesInvoiceAsync(
      int companyNetworkId,
      string? userId,
      DateTime invoiceDate,
      string? customerName,
      bool isPaid,
      bool linkWallet,
      string? notes,
      IReadOnlyList<MaterialSalesLineInput> lines,
      PricingCurrency? currency = null,
      int? erpCustomerId = null,
      CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MaterialInvoiceResult.Fail("يجب تسجيل الدخول.");
        }

        (bool periodOk, string periodMsg) = await _periodCloses.EnsurePeriodOpenAsync(
            companyNetworkId, invoiceDate, ct);
        if (!periodOk)
        {
            return MaterialInvoiceResult.Fail(periodMsg);
        }

        await using IDbContextTransaction tx = await _context.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable, ct);
        MaterialInvoiceResult build = await BuildAndSaveSalesAsync(
          companyNetworkId, userId, invoiceDate, customerName, isPaid, notes, lines, currency, erpCustomerId, ct);
        if (!build.Success || build.InvoiceId is not int invoiceId)
        {
            await tx.RollbackAsync(ct);
            return build;
        }

        if (isPaid && linkWallet)
        {
            MaterialSalesInvoice invoice = await _context.MaterialSalesInvoices
              .FirstAsync(i => i.Id == invoiceId, ct);
            MaterialInvoiceWalletResult wallet = await _walletService.ApplySaleReceiptAsync(
              companyNetworkId, invoiceId, invoice.TotalAmount, invoice.Currency, userId, ct);
            if (!wallet.Success)
            {
                await tx.RollbackAsync(ct);
                return MaterialInvoiceResult.Fail(wallet.ErrorMessage ?? "تعذر إضافة المبلغ للمحفظة.");
            }

            if (wallet.WalletTransactionId.HasValue)
            {
                invoice.WalletTransactionId = wallet.WalletTransactionId;
                await _context.SaveChangesAsync(ct);
            }
        }

        MaterialSalesInvoice saleForLedger = await _context.MaterialSalesInvoices
          .FirstAsync(i => i.Id == invoiceId, ct);
        MaterialInvoiceAccountingResult saleAcc = await _accounting.SyncSalesPaymentAsync(
          saleForLedger, userId, isPaid, linkWallet, ct);
        if (!saleAcc.Success)
        {
            await tx.RollbackAsync(ct);
            return MaterialInvoiceResult.Fail(saleAcc.ErrorMessage ?? "تعذر ربط الدفتر أو الصندوق.");
        }

        await tx.CommitAsync(ct);
        return build;
    }

    public async Task<MaterialInvoiceResult> UpdatePurchaseInvoiceAsync(
      int companyNetworkId,
      int invoiceId,
      string userId,
      DateTime invoiceDate,
      string? supplierName,
      bool isPaid,
      bool linkWallet,
      string? notes,
      int? erpSupplierId = null,
      IReadOnlyList<MaterialInvoiceLineInput>? lines = null,
      CancellationToken ct = default)
    {
        MaterialPurchaseInvoice? invoice = await _context.MaterialPurchaseInvoices
          .Include(i => i.Lines)
          .FirstOrDefaultAsync(i => i.Id == invoiceId && i.CompanyNetworkId == companyNetworkId, ct);
        if (invoice == null)
        {
            return MaterialInvoiceResult.Fail("الفاتورة غير موجودة.");
        }

        if (invoice.IsCancelled)
        {
            return MaterialInvoiceResult.Fail("لا يمكن تعديل فاتورة ملغاة.");
        }

        (int? resolvedSupplierId, string? resolvedSupplierName, string? supplierError) =
          await ResolveErpSupplierAsync(companyNetworkId, erpSupplierId, supplierName, ct);
        if (supplierError != null)
        {
            return MaterialInvoiceResult.Fail(supplierError);
        }

        (bool periodOk, string periodMsg) = await _periodCloses.EnsurePeriodOpenAsync(
            companyNetworkId, invoiceDate, ct);
        if (!periodOk)
        {
            return MaterialInvoiceResult.Fail(periodMsg);
        }

        (bool oldPeriodOk, string oldPeriodMsg) = await _periodCloses.EnsurePeriodOpenAsync(
            companyNetworkId, invoice.InvoiceDate, ct);
        if (!oldPeriodOk)
        {
            return MaterialInvoiceResult.Fail(oldPeriodMsg);
        }

        List<MaterialPurchaseInvoiceLine>? rebuiltLines = null;
        Dictionary<int, decimal>? newQtyByItem = null;
        decimal? newTotal = null;
        if (lines != null)
        {
            Dictionary<int, decimal> oldQtyForCost = invoice.Lines
              .Where(l => l.WarehouseItemId.HasValue)
              .GroupBy(l => l.WarehouseItemId!.Value)
              .ToDictionary(g => g.Key, g => g.Sum(x => x.BaseQuantity));

            (MaterialInvoiceResult? buildError, List<MaterialPurchaseInvoiceLine> built, Dictionary<int, decimal> qtyMap, decimal total) =
              await BuildPurchaseLinesForAmendAsync(
                companyNetworkId, invoice.Currency, lines, oldQtyForCost, ct);
            if (buildError != null)
            {
                return buildError;
            }

            Dictionary<int, decimal> oldQty = invoice.Lines
              .Where(l => l.WarehouseItemId.HasValue)
              .GroupBy(l => l.WarehouseItemId!.Value)
              .ToDictionary(g => g.Key, g => g.Sum(x => x.BaseQuantity));

            List<int> itemIds = oldQty.Keys.Union(qtyMap.Keys).ToList();
            Dictionary<int, decimal> onHand = await _warehouseStock.GetOnHandByItemIdAsync(
              companyNetworkId, itemIds, ct);
            foreach (int itemId in itemIds)
            {
                decimal oldQ = oldQty.GetValueOrDefault(itemId);
                decimal newQ = qtyMap.GetValueOrDefault(itemId);
                decimal delta = newQ - oldQ;
                if (delta >= 0m)
                {
                    continue;
                }

                decimal available = onHand.GetValueOrDefault(itemId);
                if (available < -delta)
                {
                    string name = invoice.Lines.FirstOrDefault(l => l.WarehouseItemId == itemId)?.ItemName
                      ?? built.FirstOrDefault(l => l.WarehouseItemId == itemId)?.ItemName
                      ?? itemId.ToString();
                    return MaterialInvoiceResult.Fail(
                      $"لا يمكن تقليل كمية «{name}» — المتاح بالمستودع ({available:0.###}) أقل من التخفيض ({-delta:0.###}).");
                }
            }

            if (PurchaseLinesMateriallyDiffer(invoice.Lines, built, invoice.TotalAmount, total))
            {
                rebuiltLines = built;
                newQtyByItem = qtyMap;
                newTotal = total;
            }
        }

        await using IDbContextTransaction tx = await _context.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable, ct);
        bool wasPaidWithWallet = invoice.IsPaid && invoice.WalletTransactionId.HasValue;
        bool effectiveLinkWallet = isPaid && (linkWallet || wasPaidWithWallet);
        decimal previousTotal = invoice.TotalAmount;
        bool linesChanged = rebuiltLines != null;
        bool totalChangedForWallet = linesChanged
            && newTotal.HasValue
            && newTotal.Value != previousTotal;

        if (wasPaidWithWallet && (!isPaid || totalChangedForWallet))
        {
            MaterialInvoiceWalletResult refund = await _walletService.RefundPurchasePaymentAsync(
              companyNetworkId, invoiceId, previousTotal, invoice.Currency, userId, ct);
            if (!refund.Success)
            {
                await tx.RollbackAsync(ct);
                return MaterialInvoiceResult.Fail(refund.ErrorMessage ?? "تعذر تنفيذ عملية الاسترجاع من المحفظة.");
            }

            invoice.WalletTransactionId = null;
            wasPaidWithWallet = false;
        }

        if (linesChanged)
        {
            MaterialInvoiceAccountingResult unwind = await _accounting.ReversePurchasePaymentAsync(
              invoice, userId, ct);
            if (!unwind.Success)
            {
                await tx.RollbackAsync(ct);
                return MaterialInvoiceResult.Fail(unwind.ErrorMessage ?? "تعذر عكس قيود الدفع قبل تعديل البنود.");
            }

            Dictionary<int, decimal> oldQty = invoice.Lines
              .Where(l => l.WarehouseItemId.HasValue)
              .GroupBy(l => l.WarehouseItemId!.Value)
              .ToDictionary(g => g.Key, g => g.Sum(x => x.BaseQuantity));

            foreach (int itemId in oldQty.Keys.Union(newQtyByItem!.Keys))
            {
                decimal delta = newQtyByItem.GetValueOrDefault(itemId) - oldQty.GetValueOrDefault(itemId);
                if (delta == 0m)
                {
                    continue;
                }

                _context.WarehouseMovements.Add(new WarehouseMovement
                {
                    CompanyNetworkId = companyNetworkId,
                    WarehouseItemId = itemId,
                    MovementType = delta > 0m ? WarehouseMovementType.In : WarehouseMovementType.Out,
                    Quantity = Math.Abs(delta),
                    MovementDate = invoiceDate.Date,
                    MaterialPurchaseInvoiceId = invoiceId,
                    Notes = $"تعديل فاتورة شراء #{invoiceId}",
                    CreatedByUserId = userId
                });
            }

            _context.MaterialPurchaseInvoiceLines.RemoveRange(invoice.Lines);
            invoice.Lines.Clear();
            foreach (MaterialPurchaseInvoiceLine line in rebuiltLines!)
            {
                line.MaterialPurchaseInvoiceId = invoiceId;
                invoice.Lines.Add(line);
            }

            invoice.TotalAmount = newTotal!.Value;
        }

        invoice.InvoiceDate = invoiceDate.Date;
        invoice.ErpSupplierId = resolvedSupplierId;
        invoice.SupplierName = resolvedSupplierName;
        invoice.Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        invoice.IsPaid = isPaid;
        invoice.PaidAt = isPaid ? invoiceDate.Date : null;

        if (isPaid && effectiveLinkWallet && !wasPaidWithWallet)
        {
            MaterialInvoiceWalletResult pay = await _walletService.ApplyPurchasePaymentAsync(
              companyNetworkId, invoiceId, invoice.TotalAmount, invoice.Currency, userId, ct);
            if (!pay.Success)
            {
                await tx.RollbackAsync(ct);
                return MaterialInvoiceResult.Fail(pay.ErrorMessage ?? "تعذر خصم قيمة الفاتورة من المحفظة.");
            }

            invoice.WalletTransactionId = pay.WalletTransactionId;
        }

        MaterialInvoiceAccountingResult acc = await _accounting.SyncPurchasePaymentAsync(
          invoice, userId, isPaid, effectiveLinkWallet, ct);
        if (!acc.Success)
        {
            await tx.RollbackAsync(ct);
            return MaterialInvoiceResult.Fail(acc.ErrorMessage ?? "تعذر ربط الدفتر أو الصندوق.");
        }

        await _context.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return MaterialInvoiceResult.Ok(invoiceId);
    }

}
