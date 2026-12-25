using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using global::RadaTik.Constants;
using global::RadaTik.Data;
using global::RadaTik.Helpers;
using global::RadaTik.Models;
using global::RadaTik.Security;
using global::RadaTik.Services;
using global::RadaTik.ViewModels.CompanyAdmin;
using System.Net;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

public partial class FeaturesController
{

    private async Task<List<CompanyServiceItemViewModel>> BuildServicesListAsync(int effectiveNetworkId)
    {
        DateTime now = DateTime.Now;

        Dictionary<string, FeaturePublicInfo> publicInfoByKey = await context.FeaturePublicInfos
            .AsNoTracking()
            .ToDictionaryAsync(f => f.FeatureKey, f => f, StringComparer.OrdinalIgnoreCase);

        List<SystemService> customServices = await context.SystemServices
            .AsNoTracking()
            .Where(s => s.IsActive)
            .OrderBy(s => s.DisplayName)
            .ToListAsync();

        List<(string Key, string DisplayName, string Category, string Description)> allServiceDefs = FeatureCatalog.All
            .OrderBy(f => f.Category)
            .ThenBy(f => f.DisplayName)
            .Select(def => (def.Key, def.DisplayName, def.Category, def.Description))
            .Concat(customServices.Select(s => (s.Key, s.DisplayName, "خدمات مخصصة", s.Description ?? "")))
            .ToList();

        List<string> subscribablePricingKeys = await context.FeaturePricings
            .AsNoTracking()
            .Where(p =>
                p.IsActive &&
                p.ChargeUnit != PricingChargeUnit.PercentOfCollectedAmount)
            .Select(p => p.FeatureKey)
            .Distinct()
            .ToListAsync();

        foreach (string pricingKey in subscribablePricingKeys.Where(k => !NonSubscribableFeatureKeys.Contains(k)))
        {
            AppendServiceDefinitionIfMissing(allServiceDefs, pricingKey);
        }

        foreach (string documentedKey in publicInfoByKey.Keys)
        {
            AppendServiceDefinitionIfMissing(allServiceDefs, documentedKey);
        }

        List<string> featureKeys = allServiceDefs.Select(d => d.Key).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        HashSet<string> enabledFeatureKeys = (await context.NetworkFeatures
            .AsNoTracking()
            .Where(f => f.NetworkId == effectiveNetworkId && f.IsEnabled)
            .Select(f => f.Key)
            .ToListAsync())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        List<NetworkServiceSubscription> activeSubs = await context.NetworkServiceSubscriptions
            .AsNoTracking()
            .Where(s =>
                s.NetworkId == effectiveNetworkId &&
                s.Status == NetworkServiceSubscriptionStatus.Active &&
                s.ExpiresAt > now &&
                featureKeys.Contains(s.FeatureKey))
            .ToListAsync();

        Dictionary<string, NetworkServiceSubscription> activeSubsByKey = activeSubs
            .GroupBy(s => s.FeatureKey, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                g => g.Key,
                g => g.OrderByDescending(x => x.ExpiresAt).First(),
                StringComparer.OrdinalIgnoreCase);

        List<NetworkServiceSubscription> allSubsForKeys = await context.NetworkServiceSubscriptions
            .AsNoTracking()
            .Where(s => s.NetworkId == effectiveNetworkId && featureKeys.Contains(s.FeatureKey))
            .ToListAsync();

        Dictionary<string, NetworkServiceSubscription> latestSubsByKey = allSubsForKeys
            .GroupBy(s => s.FeatureKey, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                g => g.Key,
                g => g.OrderByDescending(x => x.ExpiresAt).First(),
                StringComparer.OrdinalIgnoreCase);

        List<NetworkServiceRequest> pendingReqs = await context.NetworkServiceRequests
            .AsNoTracking()
            .Where(r =>
                r.NetworkId == effectiveNetworkId &&
                r.Status == NetworkServiceRequestStatus.Pending &&
                featureKeys.Contains(r.FeatureKey))
            .ToListAsync();

        Dictionary<string, NetworkServiceRequest> pendingByKey = pendingReqs
            .GroupBy(r => r.FeatureKey, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                g => g.Key,
                g => g.OrderByDescending(x => x.RequestedAt).First(),
                StringComparer.OrdinalIgnoreCase);

        List<FeaturePricing> activePricings = await context.FeaturePricings
            .AsNoTracking()
            .Where(p =>
                p.IsActive &&
                featureKeys.Contains(p.FeatureKey) &&
                p.ChargeUnit != PricingChargeUnit.PercentOfCollectedAmount)
            .OrderBy(p => p.BillingPeriod)
            .ThenBy(p => p.Id)
            .ToListAsync();

        activePricings = activePricings
            .Where(p => !NonSubscribableFeatureKeys.Contains(p.FeatureKey))
            .ToList();

        List<int> scopeNetworkIds = await PricingChargeHelper.GetCompanyScopeNetworkIdsAsync(context, effectiveNetworkId);

        List<CompanyServiceItemViewModel> servicesList = [];
        foreach ((string key, string displayName, string category, string description) in allServiceDefs)
        {
            publicInfoByKey.TryGetValue(key, out FeaturePublicInfo? pubInfo);
            activeSubsByKey.TryGetValue(key, out NetworkServiceSubscription? activeSub);
            pendingByKey.TryGetValue(key, out NetworkServiceRequest? pendingReq);

            bool hasActive = string.Equals(key, FeatureKeys.MikroTikProgramming, StringComparison.OrdinalIgnoreCase)
                ? activeSub != null
                : activeSub != null || enabledFeatureKeys.Contains(key);
            bool hasPending = pendingReq != null;
            latestSubsByKey.TryGetValue(key, out NetworkServiceSubscription? latestSub);

            string detailHtml = !string.IsNullOrWhiteSpace(pubInfo?.DetailHtml)
                ? pubInfo!.DetailHtml!
                : BuildDefaultDetailHtml(displayName, description);

            string pricingPolicyHtml = !string.IsNullOrWhiteSpace(pubInfo?.PricingPolicyHtml)
                ? pubInfo!.PricingPolicyHtml!
                : ServiceCatalogDocumentationHelper.BuildDefaultPricingPolicyHtml(displayName);

            string? renewalPolicyHtml = !string.IsNullOrWhiteSpace(pubInfo?.RenewalPolicyHtml)
                ? pubInfo!.RenewalPolicyHtml
                : ServiceCatalogDocumentationHelper.BuildDefaultRenewalPolicyHtml(displayName);

            List<CompanyServicePricingOptionViewModel> pricingOptions = [];
            foreach (FeaturePricing pricing in activePricings.Where(p => string.Equals(p.FeatureKey, key, StringComparison.OrdinalIgnoreCase)))
            {
                int multiplier = pricing.ChargeUnit == PricingChargeUnit.Flat
                    ? 1
                    : await PricingChargeHelper.GetMultiplierAsync(context, scopeNetworkIds, pricing.ChargeUnit);
                pricingOptions.Add(new()
                {
                    PricingId = pricing.Id,
                    BillingPeriod = pricing.BillingPeriod,
                    ChargeUnit = pricing.ChargeUnit,
                    AmountSYP = pricing.AmountSYP,
                    AmountUSD = pricing.AmountUSD,
                    Currency = pricing.Currency,
                    IsActive = pricing.IsActive,
                    EstimatedChargeSyp = WalletMath.CeilSyp(pricing.AmountSYP * multiplier)
                });
            }

            string? inactiveReason = null;
            if (!hasActive && !hasPending)
            {
                inactiveReason = ResolveInactiveReason(key, latestSub, pendingReq, pricingOptions);
            }

            servicesList.Add(new()
            {
                FeatureKey = key,
                DisplayName = displayName,
                Category = category,
                Description = description ?? "",
                DetailHtml = detailHtml,
                PricingPolicyHtml = pricingPolicyHtml,
                RenewalPolicyHtml = renewalPolicyHtml,
                HasActiveSubscription = hasActive,
                ExpiresAt = activeSub?.ExpiresAt,
                StartAt = activeSub?.StartAt,
                InactiveReason = inactiveReason,
                HasPendingRequest = hasPending,
                PendingRequestId = pendingReq?.Id,
                PricingOptions = pricingOptions
            });
        }

        return servicesList
            .OrderBy(s => s.Category)
            .ThenBy(s => s.DisplayName)
            .ToList();
    }
}
