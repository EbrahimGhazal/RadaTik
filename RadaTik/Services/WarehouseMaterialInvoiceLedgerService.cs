using RadaTik.Domain.Warehouse;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Models.Business;

namespace RadaTik.Services;

public sealed class WarehouseMaterialInvoiceLedgerService : IWarehouseMaterialInvoiceLedgerService
{
    public void ApplyWeightedAveragePurchaseCost(
        WarehouseItem item,
        decimal incomingQty,
        decimal unitPricePerPiece,
        PricingCurrency invoiceCurrency,
        decimal onHandBefore)
    {
        if (incomingQty <= 0m || unitPricePerPiece < 0m)
        {
            return;
        }

        PricingCurrency newCurrency = CashBoxHelper.NormalizeOperatingCurrency(invoiceCurrency);
        PricingCurrency? oldCurrency = item.PurchaseCurrency.HasValue
            ? CashBoxHelper.NormalizeOperatingCurrency(item.PurchaseCurrency.Value)
            : null;

        decimal roundedPrice = Math.Round(unitPricePerPiece, 2, MidpointRounding.AwayFromZero);
        if (!item.PurchasePrice.HasValue
            || item.PurchasePrice.Value <= 0m
            || onHandBefore <= 0m
            || (oldCurrency.HasValue && oldCurrency.Value != newCurrency))
        {
            item.PurchasePrice = roundedPrice;
            item.PurchaseCurrency = invoiceCurrency;
            return;
        }

        decimal newAvg = (onHandBefore * item.PurchasePrice.Value + incomingQty * unitPricePerPiece)
            / (onHandBefore + incomingQty);
        item.PurchasePrice = Math.Round(newAvg, 2, MidpointRounding.AwayFromZero);
        item.PurchaseCurrency = invoiceCurrency;
    }

    public decimal ComputeOnHand(IEnumerable<WarehouseMovement> movements) =>
        WarehouseStockCalculator.ComputeOnHand(movements);

    public IReadOnlyList<WarehouseItemCardLine> BuildItemCard(IEnumerable<WarehouseMovement> movements) =>
        WarehouseItemCardLedger.Build(movements);

    public WarehouseMovement CreateMovement(
        int companyNetworkId,
        int warehouseItemId,
        WarehouseMovementType movementType,
        decimal quantity,
        DateTime movementDate,
        string? createdByUserId,
        string? notes,
        int? materialPurchaseInvoiceId = null,
        int? materialSalesInvoiceId = null,
        int? warehouseStocktakeId = null) =>
        new()
        {
            CompanyNetworkId = companyNetworkId,
            WarehouseItemId = warehouseItemId,
            MovementType = movementType,
            Quantity = quantity,
            MovementDate = movementDate,
            Notes = notes,
            CreatedByUserId = createdByUserId,
            MaterialPurchaseInvoiceId = materialPurchaseInvoiceId,
            MaterialSalesInvoiceId = materialSalesInvoiceId,
            WarehouseStocktakeId = warehouseStocktakeId
        };
}
