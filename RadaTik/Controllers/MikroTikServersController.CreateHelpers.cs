using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using RadaTik.Constants;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services;
using RadaTik.Services.Clients;
using RadaTik.Services.MikroTik;
using RadaTik.Services.PricingPreview;
using RadaTik.Services.SystemAdminPricing;
using RadaTik.Helpers;
using RadaTik.Security;
using RadaTik.ViewModels.MikroTikServers;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore.Storage;

namespace RadaTik.Controllers
{
    public partial class MikroTikServersController
    {
        private static string BuildFriendlyMikroTikFetchError(string operation, Exception ex)
        {
            string rawMessage = ex.Message ?? string.Empty;
            if (rawMessage.Contains("forcibly closed", StringComparison.OrdinalIgnoreCase) ||
                rawMessage.Contains("transport connection", StringComparison.OrdinalIgnoreCase) ||
                rawMessage.Contains("timeout", StringComparison.OrdinalIgnoreCase) ||
                rawMessage.Contains("connection reset", StringComparison.OrdinalIgnoreCase) ||
                rawMessage.Contains("socket", StringComparison.OrdinalIgnoreCase))
            {
                return
                    $"تعذر {operation} من خادم MikroTik لأن الاتصال انقطع. تحقق من صحة Host/Port، " +
                    "تفعيل API أو API-SSL، والسماح بالاتصال من السيرفر.";
            }

            return $"خطأ في {operation}: {rawMessage}";
        }

        private async Task RebuildCreateViewStateAsync(ApplicationUser user, int networkId)
        {
            List<Network> networks = await NetworkHelper.GetAvailableNetworksAsync(_context, user, _userManager);
            bool requiresExplicitNetworkSelection = networks.Count > 1;
            ViewBag.Networks = new SelectList(networks, "Id", "Name", networkId);
            ViewBag.CurrentNetworkId = networkId;
            ViewBag.RequiresExplicitNetworkSelection = requiresExplicitNetworkSelection;
            await PopulateServerPricingPreviewAsync(user, networkId);
        }

        private async Task RebuildBulkCreateViewStateAsync(ApplicationUser user, int currentNetworkId, int? selectedNetworkId)
        {
            int networkForPreview = selectedNetworkId ?? currentNetworkId;
            List<Network> networks = await NetworkHelper.GetAvailableNetworksAsync(_context, user, _userManager);
            bool requiresExplicitNetworkSelection = networks.Count > 1;
            ViewBag.Networks = new SelectList(networks, "Id", "Name", selectedNetworkId);
            ViewBag.CurrentNetworkId = currentNetworkId;
            ViewBag.RequiresExplicitNetworkSelection = requiresExplicitNetworkSelection;
            await PopulateServerPricingPreviewAsync(user, networkForPreview);
        }

        private async Task PopulateServerRenewalSummaryAsync(int selectedNetworkId)
        {
            Network? selected = await _context.Networks
                .AsNoTracking()
                .FirstOrDefaultAsync(n => n.Id == selectedNetworkId);
            int companyNetworkId = selected?.ParentNetworkId ?? selectedNetworkId;

            List<int> scopeNetworkIds = await _context.Networks
                .AsNoTracking()
                .Where(n => n.Id == companyNetworkId || n.ParentNetworkId == companyNetworkId)
                .Select(n => n.Id)
                .ToListAsync();

            int activeServersCount = await _context.MikroTikServers
                .AsNoTracking()
                .CountAsync(s => s.IsActive && s.NetworkId.HasValue && scopeNetworkIds.Contains(s.NetworkId.Value));

            int additionalServersCount = Math.Max(0, activeServersCount - 1);
            (FeaturePricing? _, FeaturePricing? renewalServerPricing) = await GetServerPricingSettingsAsync();
            decimal renewalUnitPrice = renewalServerPricing != null ? WalletMath.CeilSyp(renewalServerPricing.AmountSYP) : 0m;

            ViewBag.ServerRenewalPeriodLabel = renewalServerPricing != null
                ? PricingDisplay.BillingPeriodLabel(renewalServerPricing.BillingPeriod)
                : "غير محدد";
            ViewBag.ServerRenewalHasPricing = renewalServerPricing != null;
            ViewBag.ServerRenewalActiveServers = activeServersCount;
            ViewBag.ServerRenewalAdditionalServers = additionalServersCount;
            ViewBag.ServerRenewalUnitPriceSyp = renewalUnitPrice;
            ViewBag.ServerRenewalEstimatedAmountSyp = WalletMath.CeilSyp(additionalServersCount * renewalUnitPrice);
        }

        private async Task PopulateServerPricingPreviewAsync(ApplicationUser user, int selectedNetworkId)
        {
            CreatePricingPreviewResult preview = await _pricingPreviewService.BuildAsync(
                selectedNetworkId,
                FeatureKeys.MikroTikServers,
                PricingChargeUnit.PerServer,
                PricingPreviewCounterKeys.MikroTikServers);
            PricingPreviewViewBagMapper.Apply(ViewData, "ServerPricing", preview);

            ViewBag.ServerPricingIsFirstFree = preview.TotalUnits == 0;
            ViewBag.ServerPricingCompanyName = preview.CompanyName;
            ViewBag.ServerPricingTotalServers = preview.TotalUnits;
            ViewBag.ServerPricingHasInitial = preview.HasInitialPricing;
            ViewBag.ServerPricingHasRenewal = preview.HasRenewalPricing;
            ViewBag.ServerPricingFreeInitialUnits = preview.FreeInitialUnits;
            ViewBag.ServerPricingFreeRenewalUnits = preview.FreeRenewalUnits;
            ViewBag.ServerPricingInitialSyp = preview.InitialPriceSyp;
            ViewBag.ServerPricingRenewalSyp = preview.RenewalPriceSyp;
            ViewBag.ServerPricingRenewalPeriodLabel = preview.RenewalPeriodLabel;
            ViewBag.ServerPricingShouldChargeNow = preview.ShouldChargeNow;
        }

        private async Task<(FeaturePricing? Initial, FeaturePricing? Renewal)> GetServerPricingSettingsAsync()
        {
            List<FeaturePricing> pricingRows = await _context.FeaturePricings
                .AsNoTracking()
                .Where(p =>
                    p.IsActive &&
                    p.FeatureKey == MikroTikServersFeatureKey &&
                    p.ChargeUnit == PricingChargeUnit.PerServer)
                .OrderByDescending(p => p.UpdatedAt)
                .ThenByDescending(p => p.Id)
                .ToListAsync();

            FeaturePricing? initial = pricingRows.FirstOrDefault(p => p.BillingPeriod == PricingBillingPeriod.OneTime);
            FeaturePricing? renewal = pricingRows.FirstOrDefault(p => p.BillingPeriod != PricingBillingPeriod.OneTime);
            return (initial, renewal);
        }

        private async Task EnsureServerSubscriptionAsync(
            int companyNetworkId,
            PricingBillingPeriod renewalBillingPeriod,
            DateTime now,
            CancellationToken ct)
        {
            NetworkServiceSubscription? sub = await _context.NetworkServiceSubscriptions
                .FirstOrDefaultAsync(s => s.NetworkId == companyNetworkId && s.FeatureKey == MikroTikServersFeatureKey, ct);

            if (sub == null)
            {
                sub = new NetworkServiceSubscription
                {
                    NetworkId = companyNetworkId,
                    FeatureKey = MikroTikServersFeatureKey,
                    BillingPeriod = renewalBillingPeriod,
                    StartAt = now,
                    ExpiresAt = BillingPeriodDateCalculator.AddPeriod(now, renewalBillingPeriod),
                    Status = NetworkServiceSubscriptionStatus.Active,
                    CreatedAt = now,
                    UpdatedAt = now
                };

                _context.NetworkServiceSubscriptions.Add(sub);
                await _context.SaveChangesAsync(ct);
                await _usageChargeService.InitializeBaselineAsync(companyNetworkId, sub.Id, ct);
                return;
            }

            sub.BillingPeriod = renewalBillingPeriod;
            if (sub.ExpiresAt <= now)
            {
                sub.ExpiresAt = BillingPeriodDateCalculator.AddPeriod(now, renewalBillingPeriod);
            }

            sub.Status = NetworkServiceSubscriptionStatus.Active;
            sub.UpdatedAt = now;
            await _context.SaveChangesAsync(ct);
        }

        private void ApplyClientImportOutcome(ClientImportOutcome outcome)
        {
            if (outcome.Success)
            {
                TempData["Success"] = $"✅ {outcome.SuccessMessage}";
                if (!string.IsNullOrEmpty(outcome.Warnings))
                {
                    TempData["Error"] = outcome.Warnings;
                }

                if (!string.IsNullOrEmpty(outcome.FailedUsersJson))
                {
                    TempData["ImportFailedUsersDetails"] = outcome.FailedUsersJson;
                }

                return;
            }

            if (outcome.Skipped)
            {
                TempData["Info"] = outcome.ErrorMessage ?? "تم تخطي السيرفر والمتابعة.";
                return;
            }

            string message = outcome.ErrorMessage ?? "فشل الاستيراد";
            TempData["Error"] = message.StartsWith('❌') ? message : $"❌ {message}";
        }
    }
}
