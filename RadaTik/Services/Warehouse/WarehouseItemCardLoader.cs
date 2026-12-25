using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Domain.Warehouse;
using RadaTik.Models;
using RadaTik.Models.Business;
using RadaTik.ViewModels.Warehouse;

namespace RadaTik.Services.Warehouse;

public sealed class WarehouseItemCardLoader(ApplicationDbContext context)
{
    public async Task<WarehouseItemCardViewModel?> LoadAsync(
        int companyNetworkId,
        string companyName,
        int itemId,
        CancellationToken ct = default)
    {
        WarehouseItem? item = await context.WarehouseItems
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == itemId && i.CompanyNetworkId == companyNetworkId, ct);
        if (item == null)
        {
            return null;
        }

        List<WarehouseMovement> movements = await context.WarehouseMovements
            .AsNoTracking()
            .Include(m => m.CreatedByUser)
            .Where(m => m.WarehouseItemId == itemId && m.CompanyNetworkId == companyNetworkId)
            .ToListAsync(ct);

        List<WarehouseItemCardImageViewModel> imageRows = await context.WarehouseItemImages
            .AsNoTracking()
            .Where(i => i.WarehouseItemId == itemId && i.CompanyNetworkId == companyNetworkId)
            .OrderBy(i => i.SortOrder)
            .ThenBy(i => i.Id)
            .Select(i => new WarehouseItemCardImageViewModel
            {
                Id = i.Id,
                PublicPath = i.PublicPath,
                OriginalFileName = i.OriginalFileName
            })
            .ToListAsync(ct);

        IReadOnlyList<WarehouseItemCardLine> lines = WarehouseItemCardLedger.Build(movements);
        return new WarehouseItemCardViewModel
        {
            Id = item.Id,
            Name = item.Name,
            Sku = item.Sku,
            ModelNumber = item.ModelNumber,
            Unit = item.Unit,
            Notes = item.Notes,
            IsActive = item.IsActive,
            OnHand = lines.Count == 0 ? 0m : lines[^1].BalanceAfter,
            PurchasePrice = item.PurchasePrice,
            PurchaseCurrency = item.PurchaseCurrency ?? PricingCurrency.SYP_New,
            WholesalePrice = item.WholesalePrice,
            RetailPrice = item.RetailPrice,
            CompanyName = companyName,
            ImageLimit = WarehouseItemImageService.MaxImageCount,
            InCount = movements.Count(m => m.MovementType == WarehouseMovementType.In),
            OutCount = movements.Count(m => m.MovementType == WarehouseMovementType.Out),
            Images = imageRows,
            Movements = lines.Select(ToRow).ToList()
        };
    }

    private static WarehouseItemCardMovementViewModel ToRow(WarehouseItemCardLine line)
    {
        (string typeLabel, string badgeClass) = line.Movement.MovementType switch
        {
            WarehouseMovementType.In => ("وارد", "bg-success"),
            WarehouseMovementType.Out => ("صادر", "bg-danger"),
            _ => ("تصحيح", "bg-warning text-dark")
        };

        return new WarehouseItemCardMovementViewModel
        {
            MovementDate = line.Movement.MovementDate,
            TypeLabel = typeLabel,
            BadgeClass = badgeClass,
            InQuantity = line.InQuantity,
            OutQuantity = line.OutQuantity,
            BalanceAfter = line.BalanceAfter,
            Notes = line.Movement.Notes,
            ActorName = line.Movement.CreatedByUser?.FullName ?? line.Movement.CreatedByUser?.UserName,
            SourceLabel = SourceLabel(line.SourceKind, line.SourceId),
            SourceKind = line.SourceKind,
            SourceId = line.SourceId
        };
    }

    public static string SourceLabel(WarehouseCardSourceKind kind, int? id) => kind switch
    {
        WarehouseCardSourceKind.PurchaseInvoice => $"فاتورة شراء #{id}",
        WarehouseCardSourceKind.SalesInvoice => $"فاتورة بيع #{id}",
        WarehouseCardSourceKind.Stocktake => $"جرد #{id}",
        _ => "حركة يدوية"
    };
}
