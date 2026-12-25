using RadaTik.Domain.Warehouse;
using RadaTik.Models;

namespace RadaTik.ViewModels.Warehouse;

public sealed class WarehouseItemCardViewModel
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public string? Sku { get; init; }
    public string? ModelNumber { get; init; }
    public string? Unit { get; init; }
    public string? Notes { get; init; }
    public bool IsActive { get; init; }
    public decimal OnHand { get; init; }
    public decimal? PurchasePrice { get; init; }
    public PricingCurrency PurchaseCurrency { get; init; }
    public decimal? WholesalePrice { get; init; }
    public decimal? RetailPrice { get; init; }
    public string CompanyName { get; init; } = "";
    public bool CanEditPrices { get; set; }
    public bool CanManageImages { get; set; }
    public bool LinkSources { get; set; }
    public int ImageLimit { get; init; }
    public int InCount { get; init; }
    public int OutCount { get; init; }
    public IReadOnlyList<WarehouseItemCardImageViewModel> Images { get; init; } = [];
    public IReadOnlyList<WarehouseItemCardMovementViewModel> Movements { get; init; } = [];
}

public sealed class WarehouseItemCardImageViewModel
{
    public int Id { get; init; }
    public string PublicPath { get; init; } = "";
    public string? OriginalFileName { get; init; }
}

public sealed class WarehouseItemCardMovementViewModel
{
    public DateTime MovementDate { get; init; }
    public string TypeLabel { get; init; } = "";
    public string BadgeClass { get; init; } = "";
    public decimal InQuantity { get; init; }
    public decimal OutQuantity { get; init; }
    public decimal BalanceAfter { get; init; }
    public string? Notes { get; init; }
    public string? ActorName { get; init; }
    public string SourceLabel { get; init; } = "";
    public WarehouseCardSourceKind SourceKind { get; init; }
    public int? SourceId { get; init; }
}
