using RadaTik.Models.Business;

namespace RadaTik.Domain.Warehouse;

public enum WarehouseCardSourceKind
{
    Manual = 0,
    PurchaseInvoice = 1,
    SalesInvoice = 2,
    Stocktake = 3
}

/// <summary>سطر بطاقة مادة: وارد/صادر والرصيد بعد الحركة، من الأقدم إلى الأحدث.</summary>
public sealed class WarehouseItemCardLine
{
    public required WarehouseMovement Movement { get; init; }
    public decimal InQuantity { get; init; }
    public decimal OutQuantity { get; init; }
    public decimal BalanceAfter { get; init; }
    public WarehouseCardSourceKind SourceKind { get; init; }
    public int? SourceId { get; init; }
}

public static class WarehouseItemCardLedger
{
    public static IReadOnlyList<WarehouseItemCardLine> Build(IEnumerable<WarehouseMovement> movements)
    {
        List<WarehouseItemCardLine> lines = new();
        decimal balance = 0m;
        foreach (WarehouseMovement movement in movements
            .OrderBy(m => m.MovementDate)
            .ThenBy(m => m.Id))
        {
            decimal signed = SignedQuantity(movement);
            balance += signed;
            (WarehouseCardSourceKind kind, int? sourceId) = ResolveSource(movement);
            lines.Add(new WarehouseItemCardLine
            {
                Movement = movement,
                InQuantity = signed > 0m ? signed : 0m,
                OutQuantity = signed < 0m ? -signed : 0m,
                BalanceAfter = balance,
                SourceKind = kind,
                SourceId = sourceId
            });
        }

        return lines;
    }

    public static decimal SignedQuantity(WarehouseMovement movement) =>
        movement.MovementType switch
        {
            WarehouseMovementType.In => movement.Quantity,
            WarehouseMovementType.Out => -movement.Quantity,
            WarehouseMovementType.Adjustment => movement.Quantity,
            _ => 0m
        };

    public static (WarehouseCardSourceKind Kind, int? Id) ResolveSource(WarehouseMovement movement)
    {
        if (movement.MaterialPurchaseInvoiceId is int purchaseId)
        {
            return (WarehouseCardSourceKind.PurchaseInvoice, purchaseId);
        }

        if (movement.MaterialSalesInvoiceId is int salesId)
        {
            return (WarehouseCardSourceKind.SalesInvoice, salesId);
        }

        if (movement.WarehouseStocktakeId is int stocktakeId)
        {
            return (WarehouseCardSourceKind.Stocktake, stocktakeId);
        }

        return (WarehouseCardSourceKind.Manual, null);
    }
}
