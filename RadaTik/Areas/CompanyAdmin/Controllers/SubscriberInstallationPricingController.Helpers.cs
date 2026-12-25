using Microsoft.AspNetCore.Authorization;

using Microsoft.AspNetCore.Identity;

using Microsoft.AspNetCore.Mvc;

using Microsoft.EntityFrameworkCore;

using RadaTik.Areas.CompanyAdmin.ViewModels;

using global::RadaTik.Constants;

using global::RadaTik.Data;

using global::RadaTik.Helpers;

using global::RadaTik.Models;

using global::RadaTik.Security;

using global::RadaTik.Services;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

public partial class SubscriberInstallationPricingController
{



    private async Task<SubscriberInstallationPricingPageViewModel> BuildPageModelAsync(int networkId)

    {

        string networkName = await _db.Networks

            .AsNoTracking()

            .Where(n => n.Id == networkId)

            .Select(n => n.Name)

            .FirstOrDefaultAsync() ?? $"شركة {networkId}";



        IReadOnlyList<SubscriberInstallationMaterialPrice> materialRows =

            await _pricingService.GetOrCreateMaterialPricesAsync(networkId);



        List<SubscriberInstallationMaterialPrice> materialsWithLinks = await _db.SubscriberInstallationMaterialPrices

            .AsNoTracking()

            .Include(m => m.WarehouseLinks)

            .Where(m => m.NetworkId == networkId)

            .ToListAsync();



        Dictionary<string, SubscriberInstallationMaterialPrice> materialByKey =

            materialsWithLinks.ToDictionary(m => m.MaterialKey, StringComparer.OrdinalIgnoreCase);



        List<WarehouseItemOptionViewModel> warehouseOptions = await LoadWarehouseItemOptionsAsync(networkId);

        Dictionary<int, decimal> onHandMap = warehouseOptions.ToDictionary(w => w.Id, w => w.OnHand);

        PricingWarehouseReadiness readiness = await _warehouseLinkService.GetReadinessAsync(networkId);



        return new SubscriberInstallationPricingPageViewModel

        {

            NetworkId = networkId,

            NetworkName = networkName,

            UnlinkedStockLineCount = readiness.UnlinkedStockLineCount,

            IsReadyForWarehouseFinalize = readiness.IsReadyForWarehouseFinalize,

            WarehouseItems = warehouseOptions,

            Rows = materialRows.Select(r =>

            {

                materialByKey.TryGetValue(r.MaterialKey, out SubscriberInstallationMaterialPrice? full);

                List<int> linkedIds = full?.WarehouseLinks.Select(l => l.WarehouseItemId).ToList() ?? [];

                int? defaultId = full != null

                    ? SubscriberInstallationWarehouseLinkService.ResolveDefaultWarehouseItemId(full)

                    : r.WarehouseItemId;



                return new SubscriberInstallationPricingRowViewModel

                {

                    MaterialKey = r.MaterialKey,

                    MaterialName = r.MaterialName,

                    UnitPrice = r.UnitPrice,

                    IsActive = r.IsActive,

                    DefaultWarehouseItemId = defaultId,

                    LinkedWarehouseItemIds = linkedIds.Count > 0

                        ? linkedIds

                        : r.WarehouseItemId is > 0 ? [r.WarehouseItemId.Value] : [],

                    RequiresWarehouse = SubscriberInstallationWarehouseLinkService.IsStockMaterialKey(r.MaterialKey),

                    WarehouseOnHand = defaultId.HasValue && onHandMap.TryGetValue(defaultId.Value, out decimal qty)

                        ? qty

                        : null

                };

            }).ToList()

        };

    }



    private async Task<int> ResolveCompanyNetworkIdAsync(int networkId)

    {

        Network? net = await _db.Networks.AsNoTracking().FirstOrDefaultAsync(n => n.Id == networkId);

        return net?.ParentNetworkId ?? networkId;

    }
}
