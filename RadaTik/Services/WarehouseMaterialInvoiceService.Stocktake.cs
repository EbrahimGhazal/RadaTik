using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Models.Business;

namespace RadaTik.Services;

public sealed partial class WarehouseMaterialInvoiceService
{
    public async Task<MaterialInvoiceResult> ApplyStocktakeAsync(
      int companyNetworkId,
      string? userId,
      DateTime stocktakeDate,
      DateTime? periodFrom,
      DateTime? periodTo,
      int? warehouseItemId,
      string? notes,
      IReadOnlyList<StocktakeLineInput> lines,
      CancellationToken ct = default)
    {
        if (lines == null || lines.Count == 0)
        {
            return MaterialInvoiceResult.Fail("أدخل كميات الجرد.");
        }

        (bool periodOk, string periodMsg) = await _periodCloses.EnsurePeriodOpenAsync(
            companyNetworkId, stocktakeDate, ct);
        if (!periodOk)
        {
            return MaterialInvoiceResult.Fail(periodMsg);
        }

        List<int> itemIds = lines.Select(l => l.WarehouseItemId).Distinct().ToList();
        List<WarehouseMovement> movements = await _context.WarehouseMovements
          .AsNoTracking()
          .Where(m => m.CompanyNetworkId == companyNetworkId && itemIds.Contains(m.WarehouseItemId))
          .ToListAsync(ct);

        Dictionary<int, List<WarehouseMovement>> byItem = movements
          .GroupBy(m => m.WarehouseItemId)
          .ToDictionary(g => g.Key, g => g.ToList());

        Dictionary<int, WarehouseItem> items = await _context.WarehouseItems.AsNoTracking()
          .Where(i => i.CompanyNetworkId == companyNetworkId && itemIds.Contains(i.Id))
          .ToDictionaryAsync(i => i.Id, ct);

        foreach (StocktakeLineInput input in lines)
        {
            byItem.TryGetValue(input.WarehouseItemId, out List<WarehouseMovement>? itemMovements);
            decimal systemQty = _invoiceLedger.ComputeOnHand(itemMovements ?? []);
            if (input.CountedQuantity < 0m)
            {
                return MaterialInvoiceResult.Fail("كمية الجرد لا يمكن أن تكون سالبة.");
            }

            if (systemQty + (input.CountedQuantity - systemQty) < 0m)
            {
                return MaterialInvoiceResult.Fail("نتيجة الجرد تنتج مخزوناً سالباً.");
            }
        }

        await using IDbContextTransaction tx = await _context.Database.BeginTransactionAsync(ct);

        WarehouseStocktake stocktake = new()
        {
            CompanyNetworkId = companyNetworkId,
            StocktakeDate = stocktakeDate.Date,
            PeriodFrom = periodFrom?.Date,
            PeriodTo = periodTo?.Date,
            WarehouseItemId = warehouseItemId,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            CreatedByUserId = userId
        };

        _context.WarehouseStocktakes.Add(stocktake);
        await _context.SaveChangesAsync(ct);

        List<(WarehouseMovement Movement, WarehouseItem Item, decimal Diff)> pendingGl = [];

        foreach (StocktakeLineInput input in lines)
        {
            byItem.TryGetValue(input.WarehouseItemId, out List<WarehouseMovement>? itemMovements);
            decimal systemQty = _invoiceLedger.ComputeOnHand(itemMovements ?? []);
            decimal diff = input.CountedQuantity - systemQty;
            if (diff == 0m)
            {
                continue;
            }

            stocktake.Lines.Add(new WarehouseStocktakeLine
            {
                WarehouseItemId = input.WarehouseItemId,
                SystemQuantity = systemQty,
                CountedQuantity = input.CountedQuantity,
                Difference = diff
            });

            WarehouseMovement movement = _invoiceLedger.CreateMovement(
                companyNetworkId,
                input.WarehouseItemId,
                WarehouseMovementType.Adjustment,
                diff,
                stocktake.StocktakeDate,
                userId,
                $"جرد #{stocktake.Id}",
                warehouseStocktakeId: stocktake.Id);
            _context.WarehouseMovements.Add(movement);
            if (items.TryGetValue(input.WarehouseItemId, out WarehouseItem? item))
            {
                pendingGl.Add((movement, item, diff));
            }
        }

        await _context.SaveChangesAsync(ct);

        foreach ((WarehouseMovement movement, WarehouseItem item, decimal diff) in pendingGl)
        {
            decimal unitCost = Math.Max(0m, item.PurchasePrice ?? 0m);
            decimal amount = Math.Round(Math.Abs(diff) * unitCost, 2, MidpointRounding.AwayFromZero);
            if (amount <= 0m || string.IsNullOrWhiteSpace(userId))
            {
                continue;
            }

            PricingCurrency currency = CashBoxHelper.NormalizeOperatingCurrency(
                item.PurchaseCurrency ?? PricingCurrency.SYP_New);
            (bool glOk, string glMsg) = await _ledger.SyncWarehouseAdjustmentAsync(
                companyNetworkId,
                movement.Id,
                stocktake.StocktakeDate,
                $"تسوية جرد #{stocktake.Id} — {item.Name}",
                currency,
                amount,
                inventoryIncrease: diff > 0m,
                userId,
                ct);
            if (!glOk)
            {
                await tx.RollbackAsync(ct);
                return MaterialInvoiceResult.Fail(glMsg);
            }
        }

        await tx.CommitAsync(ct);
        return MaterialInvoiceResult.Ok(stocktake.Id);
    }

    private async Task<(
      MaterialInvoiceResult? Error,
      List<MaterialPurchaseInvoiceLine> Lines,
      Dictionary<int, decimal> QtyByItem,
      decimal Total)> BuildPurchaseLinesForAmendAsync(
      int companyNetworkId,
      PricingCurrency invoiceCurrency,
      IReadOnlyList<MaterialInvoiceLineInput> lines,
      IReadOnlyDictionary<int, decimal> excludeQtyByItem,
      CancellationToken ct)
    {
        if (lines.Count == 0)
        {
            return (MaterialInvoiceResult.Fail("أضف بنداً واحداً على الأقل."), [], [], 0m);
        }

        List<WarehouseItem> existingItems = await _context.WarehouseItems
          .Where(i => i.CompanyNetworkId == companyNetworkId)
          .ToListAsync(ct);
        Dictionary<string, WarehouseItem> byKey = existingItems.ToDictionary(
          i => WarehouseMaterialQuantityHelper.BuildItemMatchKey(i.Name, i.ModelNumber),
          StringComparer.OrdinalIgnoreCase);
        Dictionary<int, WarehouseItem> byId = existingItems.ToDictionary(i => i.Id);

        List<MaterialPurchaseInvoiceLine> built = [];
        Dictionary<int, decimal> qtyByItem = [];
        Dictionary<int, decimal> pendingIn = [];
        decimal total = 0m;

        List<int> existingIds = existingItems.Select(i => i.Id).ToList();
        Dictionary<int, decimal> onHand = existingIds.Count == 0
          ? []
          : await _warehouseStock.GetOnHandByItemIdAsync(companyNetworkId, existingIds, ct);

        foreach (MaterialInvoiceLineInput input in lines)
        {
            string name = (input.ItemName ?? "").Trim();
            if (string.IsNullOrWhiteSpace(name) && input.WarehouseItemId is not > 0)
            {
                return (MaterialInvoiceResult.Fail("اسم المادة مطلوب في كل بند."), [], [], 0m);
            }

            decimal baseQty = WarehouseMaterialQuantityHelper.ComputeBaseQuantity(
              input.PackageUnit, input.PackageQuantity, input.UnitsPerPackage);
            if (baseQty <= 0m)
            {
                return (MaterialInvoiceResult.Fail($"الكمية غير صالحة للمادة «{name}»."), [], [], 0m);
            }

            if (input.UnitPrice < 0m)
            {
                return (MaterialInvoiceResult.Fail($"سعر الشراء غير صالح للمادة «{name}»."), [], [], 0m);
            }

            decimal lineTotal = input.PackageQuantity * input.UnitPrice;
            if (lineTotal <= 0m)
            {
                return (MaterialInvoiceResult.Fail($"إجمالي البند يجب أن يكون أكبر من صفر للمادة «{name}»."), [], [], 0m);
            }

            string? model = string.IsNullOrWhiteSpace(input.ModelNumber) ? null : input.ModelNumber.Trim();
            WarehouseItem item;
            if (input.WarehouseItemId is > 0 && byId.TryGetValue(input.WarehouseItemId.Value, out WarehouseItem? selected))
            {
                item = selected;
                name = item.Name;
                model = item.ModelNumber;
            }
            else
            {
                string key = WarehouseMaterialQuantityHelper.BuildItemMatchKey(name, model);
                if (!byKey.TryGetValue(key, out item!))
                {
                    item = new WarehouseItem
                    {
                        CompanyNetworkId = companyNetworkId,
                        Name = name,
                        ModelNumber = model,
                        Unit = "قطعة",
                        IsActive = true
                    };
                    _context.WarehouseItems.Add(item);
                    await _context.SaveChangesAsync(ct);
                    byKey[key] = item;
                    byId[item.Id] = item;
                }
            }

            decimal purchasePerPiece = Math.Round(lineTotal / baseQty, 4, MidpointRounding.AwayFromZero);
            decimal stockBefore = Math.Max(
              0m,
              onHand.GetValueOrDefault(item.Id)
                - excludeQtyByItem.GetValueOrDefault(item.Id)
                + pendingIn.GetValueOrDefault(item.Id));
            _invoiceLedger.ApplyWeightedAveragePurchaseCost(item, baseQty, purchasePerPiece, invoiceCurrency, stockBefore);
            pendingIn[item.Id] = pendingIn.GetValueOrDefault(item.Id) + baseQty;

            if (input.WholesalePrice is > 0m)
            {
                item.WholesalePrice = input.WholesalePrice;
            }

            if (input.RetailPrice is > 0m)
            {
                item.RetailPrice = input.RetailPrice;
            }

            built.Add(new MaterialPurchaseInvoiceLine
            {
                WarehouseItemId = item.Id,
                ItemName = name,
                ModelNumber = model,
                PackageUnit = input.PackageUnit,
                UnitsPerPackage = WarehouseMaterialQuantityHelper.NormalizeUnitsPerPackage(input.PackageUnit, input.UnitsPerPackage),
                PackageQuantity = input.PackageQuantity,
                BaseQuantity = baseQty,
                UnitPrice = input.UnitPrice,
                LineTotal = lineTotal,
                WholesalePrice = input.WholesalePrice,
                RetailPrice = input.RetailPrice
            });
            qtyByItem[item.Id] = qtyByItem.GetValueOrDefault(item.Id) + baseQty;
            total += lineTotal;
        }

        return (null, built, qtyByItem, total);
    }

    private async Task<(
      MaterialInvoiceResult? Error,
      List<MaterialSalesInvoiceLine> Lines,
      Dictionary<int, decimal> QtyByItem,
      decimal Total)> BuildSalesLinesForAmendAsync(
      int companyNetworkId,
      PricingCurrency invoiceCurrency,
      IReadOnlyList<MaterialSalesLineInput> lines,
      CancellationToken ct)
    {
        if (lines.Count == 0)
        {
            return (MaterialInvoiceResult.Fail("أضف بنداً واحداً على الأقل."), [], [], 0m);
        }

        List<int> lineItemIds = lines.Select(l => l.WarehouseItemId).Distinct().ToList();
        List<WarehouseItem> items = await _context.WarehouseItems
          .Where(i => i.CompanyNetworkId == companyNetworkId && i.IsActive && lineItemIds.Contains(i.Id))
          .ToListAsync(ct);
        Dictionary<int, WarehouseItem> itemMap = items.ToDictionary(i => i.Id);

        List<MaterialSalesInvoiceLine> built = [];
        Dictionary<int, decimal> qtyByItem = [];
        decimal total = 0m;

        foreach (MaterialSalesLineInput input in lines)
        {
            if (!itemMap.TryGetValue(input.WarehouseItemId, out WarehouseItem? item))
            {
                return (MaterialInvoiceResult.Fail("صنف غير موجود أو غير نشط."), [], [], 0m);
            }

            if (input.Quantity <= 0m || input.Quantity != decimal.Truncate(input.Quantity))
            {
                return (MaterialInvoiceResult.Fail($"الكمية يجب أن تكون عدداً صحيحاً للصنف «{item.Name}»."), [], [], 0m);
            }

            MaterialInvoiceResult? priceError = ValidateSalesLinePrice(item, input, invoiceCurrency);
            if (priceError != null)
            {
                return (priceError, [], [], 0m);
            }

            decimal unitPrice = ResolveSaleUnitPrice(item, input);
            if (unitPrice <= 0m)
            {
                return (MaterialInvoiceResult.Fail($"حدّد سعر البيع للصنف «{item.Name}»."), [], [], 0m);
            }

            // التكلفة بعملة الشراء؛ قيد COGS يُرحَّل لاحقاً بعملة التكلفة لا بعملة الفاتورة
            decimal unitCost = item.PurchasePrice is decimal pp && pp > 0m ? pp : 0m;

            decimal lineTotal = Math.Round(input.Quantity * unitPrice, 2);
            built.Add(new MaterialSalesInvoiceLine
            {
                WarehouseItemId = item.Id,
                PriceMode = input.PriceMode,
                Quantity = input.Quantity,
                UnitPrice = unitPrice,
                UnitCost = unitCost,
                LineTotal = lineTotal
            });
            qtyByItem[item.Id] = qtyByItem.GetValueOrDefault(item.Id) + input.Quantity;
            total += lineTotal;
        }

        return (null, built, qtyByItem, total);
    }

    private async Task<MaterialInvoiceResult> BuildAndSavePurchaseAsync(
      int companyNetworkId,
      string userId,
      DateTime invoiceDate,
      string? supplierName,
      bool isPaid,
      string? notes,
      IReadOnlyList<MaterialInvoiceLineInput> lines,
      PricingCurrency? currency,
      int? erpSupplierId,
      CancellationToken ct)
    {
        if (lines == null || lines.Count == 0)
        {
            return MaterialInvoiceResult.Fail("أضف بنداً واحداً على الأقل.");
        }

        (int? resolvedSupplierId, string? resolvedSupplierName, string? supplierError) =
          await ResolveErpSupplierAsync(companyNetworkId, erpSupplierId, supplierName, ct);
        if (supplierError != null)
        {
            return MaterialInvoiceResult.Fail(supplierError);
        }

        Network? company = await _context.Networks.AsNoTracking()
          .FirstOrDefaultAsync(n => n.Id == companyNetworkId, ct);
        PricingCurrency invoiceCurrency = currency ?? company?.DefaultMaterialInvoiceCurrency ?? PricingCurrency.SYP_New;

        List<WarehouseItem> existingItems = await _context.WarehouseItems
          .Where(i => i.CompanyNetworkId == companyNetworkId)
          .ToListAsync(ct);

        Dictionary<string, WarehouseItem> byKey = existingItems.ToDictionary(
          i => WarehouseMaterialQuantityHelper.BuildItemMatchKey(i.Name, i.ModelNumber),
          StringComparer.OrdinalIgnoreCase);

        Dictionary<int, WarehouseItem> byId = existingItems.ToDictionary(i => i.Id);
        Dictionary<int, decimal> onHand = existingItems.Count == 0
          ? []
          : await _warehouseStock.GetOnHandByItemIdAsync(
              companyNetworkId, existingItems.Select(i => i.Id).ToList(), ct);
        Dictionary<int, decimal> pendingIn = [];

        MaterialPurchaseInvoice invoice = new()
        {
            CompanyNetworkId = companyNetworkId,
            InvoiceDate = invoiceDate.Date,
            ErpSupplierId = resolvedSupplierId,
            SupplierName = resolvedSupplierName,
            Currency = invoiceCurrency,
            IsPaid = isPaid,
            PaidAt = isPaid ? invoiceDate.Date : null,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            CreatedByUserId = userId
        };

        decimal total = 0m;

        foreach (MaterialInvoiceLineInput input in lines)
        {
            string name = (input.ItemName ?? "").Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                return MaterialInvoiceResult.Fail("اسم المادة مطلوب في كل بند.");
            }

            decimal baseQty = WarehouseMaterialQuantityHelper.ComputeBaseQuantity(
              input.PackageUnit, input.PackageQuantity, input.UnitsPerPackage);
            if (baseQty <= 0m)
            {
                return MaterialInvoiceResult.Fail($"الكمية غير صالحة للمادة «{name}».");
            }

            if (input.UnitPrice < 0m)
            {
                return MaterialInvoiceResult.Fail($"سعر الشراء غير صالح للمادة «{name}».");
            }

            decimal lineTotal = input.PackageQuantity * input.UnitPrice;
            if (lineTotal <= 0m)
            {
                return MaterialInvoiceResult.Fail($"إجمالي البند يجب أن يكون أكبر من صفر للمادة «{name}».");
            }

            string? model = string.IsNullOrWhiteSpace(input.ModelNumber) ? null : input.ModelNumber.Trim();
            WarehouseItem item;

            if (input.WarehouseItemId is > 0 && byId.TryGetValue(input.WarehouseItemId.Value, out WarehouseItem? selected))
            {
                item = selected;
                name = item.Name;
                model = item.ModelNumber;
            }
            else
            {
                string key = WarehouseMaterialQuantityHelper.BuildItemMatchKey(name, model);
                if (!byKey.TryGetValue(key, out item!))
                {
                    item = new WarehouseItem
                    {
                        CompanyNetworkId = companyNetworkId,
                        Name = name,
                        ModelNumber = model,
                        Unit = "قطعة",
                        IsActive = true
                    };
                    _context.WarehouseItems.Add(item);
                    await _context.SaveChangesAsync(ct);
                    byKey[key] = item;
                    byId[item.Id] = item;
                }
            }

            decimal purchasePerPiece = Math.Round(lineTotal / baseQty, 4, MidpointRounding.AwayFromZero);
            decimal stockBefore = Math.Max(
              0m,
              onHand.GetValueOrDefault(item.Id) + pendingIn.GetValueOrDefault(item.Id));
            _invoiceLedger.ApplyWeightedAveragePurchaseCost(item, baseQty, purchasePerPiece, invoiceCurrency, stockBefore);
            pendingIn[item.Id] = pendingIn.GetValueOrDefault(item.Id) + baseQty;

            if (input.WholesalePrice is > 0m)
            {
                item.WholesalePrice = input.WholesalePrice;
            }

            if (input.RetailPrice is > 0m)
            {
                item.RetailPrice = input.RetailPrice;
            }

            invoice.Lines.Add(new MaterialPurchaseInvoiceLine
            {
                WarehouseItem = item,
                ItemName = name,
                ModelNumber = model,
                PackageUnit = input.PackageUnit,
                UnitsPerPackage = WarehouseMaterialQuantityHelper.NormalizeUnitsPerPackage(input.PackageUnit, input.UnitsPerPackage),
                PackageQuantity = input.PackageQuantity,
                BaseQuantity = baseQty,
                UnitPrice = input.UnitPrice,
                LineTotal = lineTotal,
                WholesalePrice = input.WholesalePrice,
                RetailPrice = input.RetailPrice
            });

            total += lineTotal;
        }

        invoice.TotalAmount = total;
        _context.MaterialPurchaseInvoices.Add(invoice);
        await _context.SaveChangesAsync(ct);

        foreach (MaterialPurchaseInvoiceLine line in invoice.Lines)
        {
            if (!line.WarehouseItemId.HasValue)
            {
                continue;
            }

            _context.WarehouseMovements.Add(_invoiceLedger.CreateMovement(
                companyNetworkId,
                line.WarehouseItemId.Value,
                WarehouseMovementType.In,
                line.BaseQuantity,
                invoice.InvoiceDate,
                userId,
                $"شراء مواد — فاتورة #{invoice.Id}",
                materialPurchaseInvoiceId: invoice.Id));
        }

        await _context.SaveChangesAsync(ct);
        return MaterialInvoiceResult.Ok(invoice.Id);
    }

}
