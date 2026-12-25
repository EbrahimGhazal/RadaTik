using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using global::RadaTik.Data;
using global::RadaTik.Models;
using global::RadaTik.Security;
using global::RadaTik.Services;
using global::RadaTik.Services.PricingPolicies;
using System.Text.Json;

namespace RadaTik.Areas.SystemAdmin.Controllers
{

    public partial class ServicesController
    {

        /// <summary>
        /// التسعير الحالي يعتمد على الليرة السورية الجديدة فقط.
        /// في حال النسبة المئوية تُخزَّن النسبة في AmountSYP (5 = 5%).
        /// AmountUSD يُصفّر دائماً في هذه المرحلة.
        /// </summary>
        private static (decimal AmountSyp, decimal AmountUsd) NormalizeAmountsForChargeUnit(
            PricingChargeUnit chargeUnit,
            decimal amountSYP,
            decimal amountUSD)
        {
            if (chargeUnit != PricingChargeUnit.PercentOfCollectedAmount)
            {
                return (amountSYP < 0m ? 0m : amountSYP, 0m);
            }

            var syp = amountSYP < 0m ? 0m : amountSYP;
            if (syp > 100m)
            {
                syp = 100m;
            }

            return (syp, 0m);
        }

        /// <summary>
        /// خدمات مخصصة (CUSTOM:*) بعد تسعيرها من مدير النظام تُفعَّل تلقائياً لجميع شركات الشبكات الرئيسية.
        /// </summary>
        private async Task TryAutoProvisionCustomServiceSubscriptionsAsync(string featureKey, FeaturePricing pricing)
        {
            if (!featureKey.StartsWith("CUSTOM:", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (!pricing.IsActive)
            {
                return;
            }

            var svcExists = await _context.SystemServices.AsNoTracking()
                .AnyAsync(s => s.Key == featureKey && s.IsActive);
            if (!svcExists)
            {
                return;
            }

            if (string.Equals(featureKey, FeatureKeys.CollectionCommission, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var companyNetworkIds = await _context.Networks.AsNoTracking()
                .Where(n => n.ParentNetworkId == null)
                .Select(n => n.Id)
                .ToListAsync();

            var now = DateTime.Now;

            foreach (var networkId in companyNetworkIds)
            {
                var existing = await _context.NetworkServiceSubscriptions
                    .FirstOrDefaultAsync(s => s.NetworkId == networkId && s.FeatureKey == featureKey);

                if (existing != null &&
                    existing.Status == NetworkServiceSubscriptionStatus.Active &&
                    existing.ExpiresAt > now)
                {
                    continue;
                }

                if (existing == null)
                {
                    var sub = new NetworkServiceSubscription
                    {
                        NetworkId = networkId,
                        FeatureKey = featureKey,
                        BillingPeriod = pricing.BillingPeriod,
                        StartAt = now,
                        ExpiresAt = AddBillingPeriod(now, pricing.BillingPeriod),
                        Status = NetworkServiceSubscriptionStatus.Active,
                        CreatedAt = now,
                        UpdatedAt = now,
                        LastApprovedRequestId = null
                    };
                    _context.NetworkServiceSubscriptions.Add(sub);
                    await _context.SaveChangesAsync();
                    await _usageChargeService.InitializeBaselineAsync(networkId, sub.Id);
                }
                else
                {
                    var baseDate = existing.ExpiresAt > now ? existing.ExpiresAt : now;
                    existing.BillingPeriod = pricing.BillingPeriod;
                    existing.Status = NetworkServiceSubscriptionStatus.Active;
                    existing.StartAt = existing.StartAt == default ? now : existing.StartAt;
                    existing.ExpiresAt = AddBillingPeriod(baseDate, pricing.BillingPeriod);
                    existing.UpdatedAt = now;
                    await _context.SaveChangesAsync();
                    await _usageChargeService.InitializeBaselineAsync(networkId, existing.Id);
                }
            }
        }

        private static DateTime AddBillingPeriod(DateTime baseDate, PricingBillingPeriod billingPeriod)
        {
            return billingPeriod switch
            {
                PricingBillingPeriod.Daily => baseDate.AddDays(1),
                PricingBillingPeriod.Monthly => baseDate.AddMonths(1),
                PricingBillingPeriod.Every3Months => baseDate.AddMonths(3),
                PricingBillingPeriod.Every6Months => baseDate.AddMonths(6),
                PricingBillingPeriod.Every12Months => baseDate.AddYears(1),
                _ => baseDate.AddYears(10)
            };
        }
    }
}
