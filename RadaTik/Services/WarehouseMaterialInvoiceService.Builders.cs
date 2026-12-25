using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Models.Business;

namespace RadaTik.Services;

public sealed partial class WarehouseMaterialInvoiceService
{
    private async Task<MaterialInvoiceResult> BuildAndSaveSalesAsync(
      int companyNetworkId,
      string userId,
      DateTime invoiceDate,
      string? customerName,
      bool isPaid,
      string? notes,
      IReadOnlyList<MaterialSalesLineInput> lines,
      PricingCurrency? currency,
      int? erpCustomerId,
      CancellationToken ct)
    {
        if (lines == null || lines.Count == 0)
        {
            return MaterialInvoiceResult.Fail("أضف بنداً واحداً على الأقل.");
        }

        (int? resolvedCustomerId, string? resolvedCustomerName, string? customerError) =
          await ResolveErpCustomerAsync(companyNetworkId, erpCustomerId, customerName, ct);
        if (customerError != null)
        {
            return MaterialInvoiceResult.Fail(customerError);
        }

        Network? company = await _context.Networks.AsNoTracking()
          .FirstOrDefaultAsync(n => n.Id == companyNetworkId, ct);
        PricingCurrency invoiceCurrency = currency ?? company?.DefaultMaterialInvoiceCurrency ?? PricingCurrency.SYP_New;

        List<int> lineItemIds = lines.Select(l => l.WarehouseItemId).Distinct().ToList();
        Dictionary<int, decimal> onHand = await _warehouseStock.GetOnHandByItemIdAsync(
          companyNetworkId, lineItemIds, ct);

        List<WarehouseItem> items = await _context.WarehouseItems
          .Where(i => i.CompanyNetworkId == companyNetworkId && i.IsActive && lineItemIds.Contains(i.Id))
          .ToListAsync(ct);
        Dictionary<int, WarehouseItem> itemMap = items.ToDictionary(i => i.Id);

        MaterialSalesInvoice invoice = new()
        {
            CompanyNetworkId = companyNetworkId,
            InvoiceDate = invoiceDate.Date,
            ErpCustomerId = resolvedCustomerId,
            CustomerName = resolvedCustomerName,
            Currency = invoiceCurrency,
            IsPaid = isPaid,
            PaidAt = isPaid ? invoiceDate.Date : null,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            CreatedByUserId = userId
        };

        decimal total = 0m;
        Dictionary<int, decimal> pendingOut = new();

        foreach (MaterialSalesLineInput input in lines)
        {
            if (!itemMap.TryGetValue(input.WarehouseItemId, out WarehouseItem? item))
            {
                return MaterialInvoiceResult.Fail("صنف غير موجود أو غير نشط.");
            }

            if (input.Quantity <= 0m || input.Quantity != decimal.Truncate(input.Quantity))
            {
                return MaterialInvoiceResult.Fail($"الكمية يجب أن تكون عدداً صحيحاً (قطعة واحدة على الأقل) للصنف «{item.Name}».");
            }

            MaterialInvoiceResult? priceError = ValidateSalesLinePrice(item, input, invoiceCurrency);
            if (priceError != null)
            {
                return priceError;
            }

            decimal unitPrice = ResolveSaleUnitPrice(item, input);
            if (unitPrice <= 0m)
            {
                return MaterialInvoiceResult.Fail($"حدّد سعر البيع للصنف «{item.Name}» (جملة/مفرق أو سعر مخصص).");
            }

            decimal already = pendingOut.GetValueOrDefault(item.Id, 0m);
            decimal available = onHand.GetValueOrDefault(item.Id, 0m) - already;
            if (available < input.Quantity)
            {
                return MaterialInvoiceResult.Fail(
                  $"الكمية غير كافية للصنف «{item.Name}» (المتاح: {available:0.###} قطعة).");
            }

            decimal lineTotal = Math.Round(input.Quantity * unitPrice, 2);
            decimal unitCost = item.PurchasePrice is decimal pp && pp > 0m ? pp : 0m;

            invoice.Lines.Add(new MaterialSalesInvoiceLine
            {
                WarehouseItemId = item.Id,
                PriceMode = input.PriceMode,
                Quantity = input.Quantity,
                UnitPrice = unitPrice,
                UnitCost = unitCost,
                LineTotal = lineTotal
            });

            pendingOut[item.Id] = already + input.Quantity;
            total += lineTotal;
        }

        invoice.TotalAmount = total;
        _context.MaterialSalesInvoices.Add(invoice);
        await _context.SaveChangesAsync(ct);

        foreach (MaterialSalesInvoiceLine line in invoice.Lines)
        {
            _context.WarehouseMovements.Add(_invoiceLedger.CreateMovement(
                companyNetworkId,
                line.WarehouseItemId,
                WarehouseMovementType.Out,
                line.Quantity,
                invoice.InvoiceDate,
                userId,
                $"بيع مواد — فاتورة #{invoice.Id}",
                materialSalesInvoiceId: invoice.Id));
        }

        await _context.SaveChangesAsync(ct);
        return MaterialInvoiceResult.Ok(invoice.Id);
    }

    private static MaterialInvoiceResult? ValidateSalesLinePrice(
      WarehouseItem item,
      MaterialSalesLineInput input,
      PricingCurrency invoiceCurrency)
    {
        if (input.UnitPrice is not > 0m)
        {
            return MaterialInvoiceResult.Fail($"أدخل سعر القطعة (الافرادي) للصنف «{item.Name}».");
        }

        if (input.PriceMode == MaterialSalePriceMode.Custom
            && item.PurchaseCurrency.HasValue
            && invoiceCurrency != item.PurchaseCurrency.Value)
        {
            return MaterialInvoiceResult.Fail(
              $"السعر المخصص للصنف «{item.Name}» يجب أن يُسجَّل بعملة الشراء ({CurrencyHelper.GetSymbol(item.PurchaseCurrency.Value)}). غيّر عملة الفاتورة أو اختر جملة/مفرق.");
        }

        return null;
    }

    private static bool PurchaseLinesMateriallyDiffer(
      IEnumerable<MaterialPurchaseInvoiceLine> existing,
      IReadOnlyList<MaterialPurchaseInvoiceLine> rebuilt,
      decimal oldTotal,
      decimal newTotal)
    {
        if (oldTotal != newTotal || existing.Count() != rebuilt.Count)
        {
            return true;
        }

        var oldKeys = existing
          .OrderBy(l => l.WarehouseItemId ?? 0)
          .ThenBy(l => l.ItemName)
          .Select(l => (
              l.WarehouseItemId,
              Name: (l.ItemName ?? "").Trim(),
              l.BaseQuantity,
              l.UnitPrice,
              l.PackageQuantity,
              l.PackageUnit,
              l.UnitsPerPackage))
          .ToList();
        var newKeys = rebuilt
          .OrderBy(l => l.WarehouseItemId ?? 0)
          .ThenBy(l => l.ItemName)
          .Select(l => (
              l.WarehouseItemId,
              Name: (l.ItemName ?? "").Trim(),
              l.BaseQuantity,
              l.UnitPrice,
              l.PackageQuantity,
              l.PackageUnit,
              l.UnitsPerPackage))
          .ToList();

        return !oldKeys.SequenceEqual(newKeys);
    }

    private static bool SalesLinesMateriallyDiffer(
      IEnumerable<MaterialSalesInvoiceLine> existing,
      IReadOnlyList<MaterialSalesInvoiceLine> rebuilt,
      decimal oldTotal,
      decimal newTotal)
    {
        if (oldTotal != newTotal || existing.Count() != rebuilt.Count)
        {
            return true;
        }

        var oldKeys = existing
          .OrderBy(l => l.WarehouseItemId)
          .Select(l => (l.WarehouseItemId, l.Quantity, l.UnitPrice, l.PriceMode, l.UnitCost))
          .ToList();
        var newKeys = rebuilt
          .OrderBy(l => l.WarehouseItemId)
          .Select(l => (l.WarehouseItemId, l.Quantity, l.UnitPrice, l.PriceMode, l.UnitCost))
          .ToList();

        return !oldKeys.SequenceEqual(newKeys);
    }

    private static decimal ResolveSaleUnitPrice(WarehouseItem item, MaterialSalesLineInput input)
    {
        if (input.UnitPrice > 0m)
        {
            return input.UnitPrice;
        }

        if (input.CustomUnitPrice is > 0m)
        {
            return input.CustomUnitPrice.Value;
        }

        return input.PriceMode switch
        {
            MaterialSalePriceMode.Wholesale => item.WholesalePrice ?? 0m,
            MaterialSalePriceMode.Retail => item.RetailPrice ?? 0m,
            _ => 0m
        };
    }

    private async Task<(int? Id, string? Name, string? Error)> ResolveErpCustomerAsync(
      int companyNetworkId,
      int? erpCustomerId,
      string? customerName,
      CancellationToken ct)
    {
        if (erpCustomerId is > 0)
        {
            ErpCustomer? customer = await _context.ErpCustomers.AsNoTracking()
              .FirstOrDefaultAsync(c => c.Id == erpCustomerId && c.CompanyNetworkId == companyNetworkId && c.IsActive, ct);
            if (customer == null)
            {
                return (null, null, "عميل ERP غير موجود أو غير نشط.");
            }

            return (customer.Id, customer.Name, null);
        }

        return (null, string.IsNullOrWhiteSpace(customerName) ? null : customerName.Trim(), null);
    }

    private async Task<(int? Id, string? Name, string? Error)> ResolveErpSupplierAsync(
      int companyNetworkId,
      int? erpSupplierId,
      string? supplierName,
      CancellationToken ct)
    {
        if (erpSupplierId is > 0)
        {
            ErpSupplier? supplier = await _context.ErpSuppliers.AsNoTracking()
              .FirstOrDefaultAsync(s => s.Id == erpSupplierId && s.CompanyNetworkId == companyNetworkId && s.IsActive, ct);
            if (supplier == null)
            {
                return (null, null, "مورد ERP غير موجود أو غير نشط.");
            }

            return (supplier.Id, supplier.Name, null);
        }

        return (null, string.IsNullOrWhiteSpace(supplierName) ? null : supplierName.Trim(), null);
    }
}
