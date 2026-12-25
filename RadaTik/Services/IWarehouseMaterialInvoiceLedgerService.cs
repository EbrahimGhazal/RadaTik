using RadaTik.Domain.Warehouse;
using RadaTik.Models;
using RadaTik.Models.Business;

namespace RadaTik.Services;

/// <summary>منطق دفتر حركات المستودع ومتوسط التكلفة لفواتير المواد.</summary>
public interface IWarehouseMaterialInvoiceLedgerService
{
    /// <summary>
    /// متوسط تكلفة مرجّح: (رصيد×متوسط قديم + وارد×سعر) / (رصيد+وارد).
    /// عند تغيّر العملة أو رصيد صفر يُستبدل المتوسط بالسعر الجديد.
    /// </summary>
    void ApplyWeightedAveragePurchaseCost(
        WarehouseItem item,
        decimal incomingQty,
        decimal unitPricePerPiece,
        PricingCurrency invoiceCurrency,
        decimal onHandBefore);

    decimal ComputeOnHand(IEnumerable<WarehouseMovement> movements);

    IReadOnlyList<WarehouseItemCardLine> BuildItemCard(IEnumerable<WarehouseMovement> movements);

    WarehouseMovement CreateMovement(
        int companyNetworkId,
        int warehouseItemId,
        WarehouseMovementType movementType,
        decimal quantity,
        DateTime movementDate,
        string? createdByUserId,
        string? notes,
        int? materialPurchaseInvoiceId = null,
        int? materialSalesInvoiceId = null,
        int? warehouseStocktakeId = null);
}
