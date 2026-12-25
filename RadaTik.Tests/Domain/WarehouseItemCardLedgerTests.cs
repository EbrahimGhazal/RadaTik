using RadaTik.Domain.Warehouse;
using RadaTik.Models.Business;
using Xunit;

namespace RadaTik.Tests.Domain;

public class WarehouseItemCardLedgerTests
{
    [Fact]
    public void Build_OrdersByDateThenId_AndKeepsRunningBalance()
    {
        WarehouseMovement[] movements =
        [
            Move(3, new DateTime(2026, 3, 1), WarehouseMovementType.Out, 4m),
            Move(1, new DateTime(2026, 1, 1), WarehouseMovementType.In, 10m),
            Move(2, new DateTime(2026, 1, 1), WarehouseMovementType.In, 2m),
            Move(4, new DateTime(2026, 4, 1), WarehouseMovementType.Adjustment, -1m)
        ];

        IReadOnlyList<WarehouseItemCardLine> lines = WarehouseItemCardLedger.Build(movements);

        Assert.Equal([1, 2, 3, 4], lines.Select(l => l.Movement.Id).ToArray());
        Assert.Equal([10m, 12m, 8m, 7m], lines.Select(l => l.BalanceAfter).ToArray());
        Assert.Equal(4m, lines[2].OutQuantity);
        Assert.Equal(0m, lines[2].InQuantity);
        Assert.Equal(1m, lines[3].OutQuantity);
        Assert.Equal(WarehouseStockCalculator.ComputeOnHand(movements), lines[^1].BalanceAfter);
    }

    [Fact]
    public void ResolveSource_PrefersPurchaseThenSaleThenStocktake()
    {
        (WarehouseCardSourceKind kind, int? id) = WarehouseItemCardLedger.ResolveSource(new WarehouseMovement
        {
            MaterialPurchaseInvoiceId = 9,
            MaterialSalesInvoiceId = 4,
            WarehouseStocktakeId = 2
        });

        Assert.Equal(WarehouseCardSourceKind.PurchaseInvoice, kind);
        Assert.Equal(9, id);

        (kind, id) = WarehouseItemCardLedger.ResolveSource(new WarehouseMovement
        {
            MaterialSalesInvoiceId = 4
        });
        Assert.Equal(WarehouseCardSourceKind.SalesInvoice, kind);
        Assert.Equal(4, id);

        (kind, id) = WarehouseItemCardLedger.ResolveSource(new WarehouseMovement());
        Assert.Equal(WarehouseCardSourceKind.Manual, kind);
        Assert.Null(id);
    }

    [Fact]
    public void Build_Empty_ReturnsNoLines()
    {
        Assert.Empty(WarehouseItemCardLedger.Build([]));
    }

    private static WarehouseMovement Move(int id, DateTime date, WarehouseMovementType type, decimal quantity) =>
        new()
        {
            Id = id,
            MovementDate = date,
            MovementType = type,
            Quantity = quantity
        };
}
