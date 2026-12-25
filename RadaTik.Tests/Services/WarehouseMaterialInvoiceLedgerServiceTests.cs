using RadaTik.Domain.Warehouse;
using RadaTik.Models;
using RadaTik.Models.Business;
using RadaTik.Services;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class WarehouseMaterialInvoiceLedgerServiceTests
{
    [Fact]
    public void ApplyWeightedAveragePurchaseCost_EmptyStock_SetsNewPrice()
    {
        WarehouseMaterialInvoiceLedgerService sut = new();
        WarehouseItem item = new()
        {
            Name = "Cable",
            PurchasePrice = 10m,
            PurchaseCurrency = PricingCurrency.SYP_New
        };

        sut.ApplyWeightedAveragePurchaseCost(item, incomingQty: 5m, unitPricePerPiece: 20m,
            PricingCurrency.SYP_New, onHandBefore: 0m);

        Assert.Equal(20m, item.PurchasePrice);
        Assert.Equal(PricingCurrency.SYP_New, item.PurchaseCurrency);
    }

    [Fact]
    public void ApplyWeightedAveragePurchaseCost_ZeroIncoming_LeavesPriceUnchanged()
    {
        WarehouseMaterialInvoiceLedgerService sut = new();
        WarehouseItem item = new()
        {
            Name = "Cable",
            PurchasePrice = 12.5m,
            PurchaseCurrency = PricingCurrency.USD
        };

        sut.ApplyWeightedAveragePurchaseCost(item, incomingQty: 0m, unitPricePerPiece: 99m,
            PricingCurrency.USD, onHandBefore: 10m);

        Assert.Equal(12.5m, item.PurchasePrice);
        Assert.Equal(PricingCurrency.USD, item.PurchaseCurrency);
    }

    [Fact]
    public void ApplyWeightedAveragePurchaseCost_ExistingStock_ComputesWeightedAverage()
    {
        WarehouseMaterialInvoiceLedgerService sut = new();
        WarehouseItem item = new()
        {
            Name = "Router",
            PurchasePrice = 100m,
            PurchaseCurrency = PricingCurrency.USD
        };

        // (10*100 + 10*200) / 20 = 150
        sut.ApplyWeightedAveragePurchaseCost(item, incomingQty: 10m, unitPricePerPiece: 200m,
            PricingCurrency.USD, onHandBefore: 10m);

        Assert.Equal(150m, item.PurchasePrice);
    }

    [Fact]
    public void ComputeOnHand_AndBuildItemCard_AgreeOnBalance()
    {
        WarehouseMaterialInvoiceLedgerService sut = new();
        WarehouseMovement[] movements =
        [
            new() { Id = 1, MovementDate = new DateTime(2026, 1, 1), MovementType = WarehouseMovementType.In, Quantity = 10m },
            new() { Id = 2, MovementDate = new DateTime(2026, 2, 1), MovementType = WarehouseMovementType.Out, Quantity = 3m }
        ];

        decimal onHand = sut.ComputeOnHand(movements);
        IReadOnlyList<WarehouseItemCardLine> card = sut.BuildItemCard(movements);

        Assert.Equal(7m, onHand);
        Assert.Equal(7m, card[^1].BalanceAfter);
        Assert.Equal(WarehouseCardSourceKind.Manual, card[0].SourceKind);
    }

    [Fact]
    public void CreateMovement_SetsPurchaseInvoiceSource()
    {
        WarehouseMaterialInvoiceLedgerService sut = new();

        WarehouseMovement movement = sut.CreateMovement(
            companyNetworkId: 3,
            warehouseItemId: 9,
            WarehouseMovementType.In,
            quantity: 4m,
            movementDate: new DateTime(2026, 3, 1),
            createdByUserId: "u1",
            notes: "شراء",
            materialPurchaseInvoiceId: 55);

        Assert.Equal(3, movement.CompanyNetworkId);
        Assert.Equal(9, movement.WarehouseItemId);
        Assert.Equal(WarehouseMovementType.In, movement.MovementType);
        Assert.Equal(4m, movement.Quantity);
        Assert.Equal(55, movement.MaterialPurchaseInvoiceId);
        Assert.Equal("u1", movement.CreatedByUserId);
    }
}
