using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Models.Business;

namespace RadaTik.Services;

public sealed partial class WarehouseMaterialInvoiceService
{
    public async Task<MaterialInvoiceResult> CancelPurchaseInvoiceAsync(
      int companyNetworkId,
      int invoiceId,
      string userId,
      bool refundWallet,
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
            return MaterialInvoiceResult.Fail("الفاتورة ملغاة مسبقاً.");
        }

        (bool periodOk, string periodMsg) = await _periodCloses.EnsurePeriodOpenAsync(
            companyNetworkId, invoice.InvoiceDate, ct);
        if (!periodOk)
        {
            return MaterialInvoiceResult.Fail(periodMsg);
        }

        List<int> itemIds = invoice.Lines
          .Where(l => l.WarehouseItemId.HasValue)
          .Select(l => l.WarehouseItemId!.Value)
          .Distinct()
          .ToList();

        Dictionary<int, decimal> onHand = await _warehouseStock.GetOnHandByItemIdAsync(
          companyNetworkId, itemIds, ct);

        foreach (MaterialPurchaseInvoiceLine line in invoice.Lines)
        {
            if (!line.WarehouseItemId.HasValue)
            {
                continue;
            }

            decimal available = onHand.GetValueOrDefault(line.WarehouseItemId.Value, 0m);
            if (available < line.BaseQuantity)
            {
                return MaterialInvoiceResult.Fail(
                  $"لا يمكن الإلغاء — الكمية المتبقية من «{line.ItemName}» ({available:0.###}) أقل من المشتراة ({line.BaseQuantity:0.###}).");
            }
        }

        await using IDbContextTransaction tx = await _context.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable, ct);

        // فاتورة محفظة: الاسترجاع إلزامي حتى لا ينفصل رصيد المحفظة عن قيد 1300
        if (invoice.IsPaid && invoice.WalletTransactionId.HasValue)
        {
            if (!refundWallet)
            {
                await tx.RollbackAsync(ct);
                return MaterialInvoiceResult.Fail(
                  "هذه الفاتورة مدفوعة من المحفظة — يجب تفعيل استرجاع المحفظة عند الإلغاء.");
            }

            MaterialInvoiceWalletResult refund = await _walletService.RefundPurchasePaymentAsync(
              companyNetworkId, invoiceId, invoice.TotalAmount, invoice.Currency, userId, ct);
            if (!refund.Success)
            {
                await tx.RollbackAsync(ct);
                return MaterialInvoiceResult.Fail(refund.ErrorMessage ?? "تعذر تنفيذ استرجاع المحفظة لفاتورة الشراء.");
            }

            invoice.WalletTransactionId = null;
        }

        MaterialInvoiceAccountingResult reversePurchase = await _accounting.ReversePurchasePaymentAsync(
          invoice, userId, ct);
        if (!reversePurchase.Success)
        {
            await tx.RollbackAsync(ct);
            return MaterialInvoiceResult.Fail(reversePurchase.ErrorMessage ?? "تعذر عكس قيد دفتر/صندوق فاتورة الشراء.");
        }

        foreach (MaterialPurchaseInvoiceLine line in invoice.Lines)
        {
            if (!line.WarehouseItemId.HasValue)
            {
                continue;
            }

            _context.WarehouseMovements.Add(new WarehouseMovement
            {
                CompanyNetworkId = companyNetworkId,
                WarehouseItemId = line.WarehouseItemId.Value,
                MovementType = WarehouseMovementType.Out,
                Quantity = line.BaseQuantity,
                MovementDate = DateTime.Today,
                MaterialPurchaseInvoiceId = invoiceId,
                Notes = $"إلغاء فاتورة شراء #{invoiceId}",
                CreatedByUserId = userId
            });
        }

        invoice.IsCancelled = true;
        invoice.CancelledAt = DateTime.UtcNow;
        invoice.IsPaid = false;
        invoice.PaidAt = null;
        invoice.WalletTransactionId = null;

        await _context.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return MaterialInvoiceResult.Ok(invoiceId);
    }

    public async Task<MaterialInvoiceResult> UpdateSalesInvoiceAsync(
      int companyNetworkId,
      int invoiceId,
      string userId,
      DateTime invoiceDate,
      string? customerName,
      bool isPaid,
      bool linkWallet,
      string? notes,
      int? erpCustomerId = null,
      IReadOnlyList<MaterialSalesLineInput>? lines = null,
      CancellationToken ct = default)
    {
        MaterialSalesInvoice? invoice = await _context.MaterialSalesInvoices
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

        (int? resolvedCustomerId, string? resolvedCustomerName, string? customerError) =
          await ResolveErpCustomerAsync(companyNetworkId, erpCustomerId, customerName, ct);
        if (customerError != null)
        {
            return MaterialInvoiceResult.Fail(customerError);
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

        List<MaterialSalesInvoiceLine>? rebuiltLines = null;
        Dictionary<int, decimal>? newQtyByItem = null;
        decimal? newTotal = null;
        if (lines != null)
        {
            (MaterialInvoiceResult? buildError, List<MaterialSalesInvoiceLine> built, Dictionary<int, decimal> qtyMap, decimal total) =
              await BuildSalesLinesForAmendAsync(companyNetworkId, invoice.Currency, lines, ct);
            if (buildError != null)
            {
                return buildError;
            }

            Dictionary<int, decimal> oldQty = invoice.Lines
              .GroupBy(l => l.WarehouseItemId)
              .ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));

            List<int> itemIds = oldQty.Keys.Union(qtyMap.Keys).ToList();
            Dictionary<int, decimal> onHand = await _warehouseStock.GetOnHandByItemIdAsync(
              companyNetworkId, itemIds, ct);
            foreach (int itemId in itemIds)
            {
                decimal oldQ = oldQty.GetValueOrDefault(itemId);
                decimal newQ = qtyMap.GetValueOrDefault(itemId);
                // زيادة كمية البيع = خروج إضافي من المخزون
                decimal extraOut = newQ - oldQ;
                if (extraOut <= 0m)
                {
                    continue;
                }

                decimal available = onHand.GetValueOrDefault(itemId);
                if (available < extraOut)
                {
                    string name = built.FirstOrDefault(l => l.WarehouseItemId == itemId)?.WarehouseItem?.Name
                      ?? itemId.ToString();
                    return MaterialInvoiceResult.Fail(
                      $"الكمية غير كافية لزيادة بيع الصنف #{itemId} (المتاح: {available:0.###}، الزيادة: {extraOut:0.###}).");
                }
            }

            if (SalesLinesMateriallyDiffer(invoice.Lines, built, invoice.TotalAmount, total))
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
            MaterialInvoiceWalletResult refund = await _walletService.RefundSaleReceiptAsync(
              companyNetworkId, invoiceId, previousTotal, invoice.Currency, userId, ct);
            if (!refund.Success)
            {
                await tx.RollbackAsync(ct);
                return MaterialInvoiceResult.Fail(refund.ErrorMessage ?? "تعذر تنفيذ استرجاع المحفظة لفاتورة البيع.");
            }

            invoice.WalletTransactionId = null;
            wasPaidWithWallet = false;
        }

        if (linesChanged)
        {
            MaterialInvoiceAccountingResult unwind = await _accounting.ReverseSalesPaymentAsync(
              invoice, userId, ct);
            if (!unwind.Success)
            {
                await tx.RollbackAsync(ct);
                return MaterialInvoiceResult.Fail(unwind.ErrorMessage ?? "تعذر عكس قيود الدفع قبل تعديل البنود.");
            }

            Dictionary<int, decimal> oldQty = invoice.Lines
              .GroupBy(l => l.WarehouseItemId)
              .ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));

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
                    // زيادة البيع = Out، تقليل البيع = إرجاع In
                    MovementType = delta > 0m ? WarehouseMovementType.Out : WarehouseMovementType.In,
                    Quantity = Math.Abs(delta),
                    MovementDate = invoiceDate.Date,
                    MaterialSalesInvoiceId = invoiceId,
                    Notes = $"تعديل فاتورة بيع #{invoiceId}",
                    CreatedByUserId = userId
                });
            }

            _context.MaterialSalesInvoiceLines.RemoveRange(invoice.Lines);
            invoice.Lines.Clear();
            foreach (MaterialSalesInvoiceLine line in rebuiltLines!)
            {
                line.MaterialSalesInvoiceId = invoiceId;
                invoice.Lines.Add(line);
            }

            invoice.TotalAmount = newTotal!.Value;
        }

        invoice.InvoiceDate = invoiceDate.Date;
        invoice.ErpCustomerId = resolvedCustomerId;
        invoice.CustomerName = resolvedCustomerName;
        invoice.Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        invoice.IsPaid = isPaid;
        invoice.PaidAt = isPaid ? invoiceDate.Date : null;

        if (isPaid && effectiveLinkWallet && !wasPaidWithWallet)
        {
            MaterialInvoiceWalletResult receipt = await _walletService.ApplySaleReceiptAsync(
              companyNetworkId, invoiceId, invoice.TotalAmount, invoice.Currency, userId, ct);
            if (!receipt.Success)
            {
                await tx.RollbackAsync(ct);
                return MaterialInvoiceResult.Fail(receipt.ErrorMessage ?? "تعذر إضافة قيمة الفاتورة إلى المحفظة.");
            }

            invoice.WalletTransactionId = receipt.WalletTransactionId;
        }

        MaterialInvoiceAccountingResult acc = await _accounting.SyncSalesPaymentAsync(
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

    public async Task<MaterialInvoiceResult> CancelSalesInvoiceAsync(
      int companyNetworkId,
      int invoiceId,
      string userId,
      bool refundWallet,
      CancellationToken ct = default)
    {
        MaterialSalesInvoice? invoice = await _context.MaterialSalesInvoices
          .Include(i => i.Lines)
          .FirstOrDefaultAsync(i => i.Id == invoiceId && i.CompanyNetworkId == companyNetworkId, ct);
        if (invoice == null)
        {
            return MaterialInvoiceResult.Fail("الفاتورة غير موجودة.");
        }

        if (invoice.IsCancelled)
        {
            return MaterialInvoiceResult.Fail("الفاتورة ملغاة مسبقاً.");
        }

        (bool periodOk, string periodMsg) = await _periodCloses.EnsurePeriodOpenAsync(
            companyNetworkId, invoice.InvoiceDate, ct);
        if (!periodOk)
        {
            return MaterialInvoiceResult.Fail(periodMsg);
        }

        await using IDbContextTransaction tx = await _context.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable, ct);

        if (invoice.IsPaid && invoice.WalletTransactionId.HasValue)
        {
            if (!refundWallet)
            {
                await tx.RollbackAsync(ct);
                return MaterialInvoiceResult.Fail(
                  "هذه الفاتورة محصّلة إلى المحفظة — يجب تفعيل استرجاع المحفظة عند الإلغاء.");
            }

            MaterialInvoiceWalletResult refund = await _walletService.RefundSaleReceiptAsync(
              companyNetworkId, invoiceId, invoice.TotalAmount, invoice.Currency, userId, ct);
            if (!refund.Success)
            {
                await tx.RollbackAsync(ct);
                return MaterialInvoiceResult.Fail(refund.ErrorMessage ?? "تعذر تنفيذ استرجاع المحفظة عند إلغاء فاتورة البيع.");
            }

            invoice.WalletTransactionId = null;
        }

        MaterialInvoiceAccountingResult reverseSale = await _accounting.ReverseSalesPaymentAsync(
          invoice, userId, ct);
        if (!reverseSale.Success)
        {
            await tx.RollbackAsync(ct);
            return MaterialInvoiceResult.Fail(reverseSale.ErrorMessage ?? "تعذر عكس قيد دفتر/صندوق فاتورة البيع.");
        }

        foreach (MaterialSalesInvoiceLine line in invoice.Lines)
        {
            _context.WarehouseMovements.Add(new WarehouseMovement
            {
                CompanyNetworkId = companyNetworkId,
                WarehouseItemId = line.WarehouseItemId,
                MovementType = WarehouseMovementType.In,
                Quantity = line.Quantity,
                MovementDate = DateTime.Today,
                MaterialSalesInvoiceId = invoiceId,
                Notes = $"إلغاء فاتورة بيع #{invoiceId}",
                CreatedByUserId = userId
            });
        }

        invoice.IsCancelled = true;
        invoice.CancelledAt = DateTime.UtcNow;
        invoice.IsPaid = false;
        invoice.PaidAt = null;
        invoice.WalletTransactionId = null;

        await _context.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return MaterialInvoiceResult.Ok(invoiceId);
    }

}
