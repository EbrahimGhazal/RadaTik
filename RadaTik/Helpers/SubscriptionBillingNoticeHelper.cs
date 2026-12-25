using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Security;

namespace RadaTik.Helpers;

public sealed class SubscriptionBillingNoticePreview
{
    public int SubscriptionId { get; init; }
    public string FeatureKey { get; init; } = string.Empty;
    public string ServiceName { get; init; } = string.Empty;
    public string ServiceDescription { get; init; } = string.Empty;
    public PricingBillingPeriod BillingPeriod { get; init; }
    public string BillingPeriodLabel { get; init; } = string.Empty;
    public DateTime DueAt { get; init; }
    public PricingChargeUnit ChargeUnit { get; init; }
    public string ChargeUnitLabel { get; init; } = string.Empty;
    public decimal UnitPriceSyp { get; init; }
    public int Multiplier { get; init; }
    public decimal ChargeAmountSyp { get; init; }
    public decimal? WalletBalanceSyp { get; init; }
    public bool PricingFound { get; init; }
    public string Reason { get; init; } = string.Empty;
    public string ShortMessage { get; init; } = string.Empty;
    public string DetailedSummary { get; init; } = string.Empty;
}

public static class SubscriptionBillingNoticeHelper
{
    public static string ResolveServiceName(string featureKey)
    {
        FeatureCatalog.FeatureDefinition? def = FeatureCatalog.All
            .FirstOrDefault(f => string.Equals(f.Key, featureKey, StringComparison.OrdinalIgnoreCase));
        return def?.DisplayName ?? featureKey;
    }

    public static string ResolveServiceDescription(string featureKey)
    {
        FeatureCatalog.FeatureDefinition? def = FeatureCatalog.All
            .FirstOrDefault(f => string.Equals(f.Key, featureKey, StringComparison.OrdinalIgnoreCase));
        return def?.Description ?? "اشتراك خدمة دوري على منصة RADATIK.";
    }

    public static async Task<SubscriptionBillingNoticePreview?> BuildPreviewAsync(
        ApplicationDbContext db,
        int subscriptionId,
        CancellationToken ct = default)
    {
        NetworkServiceSubscription? sub = await db.NetworkServiceSubscriptions
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == subscriptionId, ct);
        if (sub == null)
        {
            return null;
        }

        return await BuildPreviewAsync(db, sub, ct);
    }

    public static async Task<SubscriptionBillingNoticePreview> BuildPreviewAsync(
        ApplicationDbContext db,
        NetworkServiceSubscription sub,
        CancellationToken ct = default)
    {
        string serviceName = ResolveServiceName(sub.FeatureKey);
        string serviceDescription = ResolveServiceDescription(sub.FeatureKey);
        string periodLabel = PricingDisplay.BillingPeriodLabel(sub.BillingPeriod);

        FeaturePricing? pricing = await db.FeaturePricings
            .AsNoTracking()
            .FirstOrDefaultAsync(p =>
                p.IsActive &&
                p.FeatureKey == sub.FeatureKey &&
                p.BillingPeriod == sub.BillingPeriod, ct);

        decimal? walletBalance = await db.Networks
            .AsNoTracking()
            .Where(n => n.Id == sub.NetworkId)
            .Select(n => (decimal?)n.Balance)
            .FirstOrDefaultAsync(ct);

        int multiplier = 1;
        decimal unitPrice = 0m;
        decimal chargeAmount = 0m;
        PricingChargeUnit chargeUnit = PricingChargeUnit.Flat;
        bool pricingFound = pricing != null;

        if (pricing != null && pricing.ChargeUnit != PricingChargeUnit.PercentOfCollectedAmount)
        {
            chargeUnit = pricing.ChargeUnit;
            unitPrice = pricing.AmountSYP;
            List<int> networkIds = await PricingChargeHelper.GetCompanyScopeNetworkIdsAsync(db, sub.NetworkId);
            DateTime cycleEnd = sub.ExpiresAt;
            DateTime cycleStart = SubtractPeriod(cycleEnd, sub.BillingPeriod);

            multiplier = pricing.ChargeUnit == PricingChargeUnit.PerRequest
                ? await PricingChargeHelper.GetMultiplierAsync(db, networkIds, pricing.ChargeUnit, cycleStart, cycleEnd)
                : await PricingChargeHelper.GetMultiplierAsync(db, networkIds, pricing.ChargeUnit);

            if (sub.FeatureKey == FeatureKeys.MikroTikServers &&
                pricing.ChargeUnit == PricingChargeUnit.PerServer)
            {
                multiplier = Math.Max(0, multiplier - 1);
            }

            chargeAmount = WalletMath.CeilSyp(unitPrice * multiplier);
        }

        string unitLabel = PricingDisplay.ChargeUnitLabel(chargeUnit);
        string reason =
            $"سيتم خصم رسم تجديد اشتراك خدمة «{serviceName}» تلقائياً من محفظة الشركة عند حلول تاريخ الاستحقاق، مقابل استمرار تفعيل الخدمة خلال الدورة التالية ({periodLabel}).";

        string amountText = pricingFound
            ? $"{chargeAmount:N0} ل.س"
            : "غير محدد (لا يوجد تسعير نشط)";

        string calcText = pricingFound
            ? (chargeUnit == PricingChargeUnit.Flat
                ? $"مبلغ ثابت {unitPrice:N0} ل.س"
                : $"{unitPrice:N0} ل.س × {multiplier} ({unitLabel})")
            : "—";

        string shortMessage =
            $"خدمة «{serviceName}» تستحق التجديد خلال 3 أيام ({sub.ExpiresAt:yyyy/MM/dd HH:mm}). " +
            $"سبب الحسم: تجديد اشتراك دوري ({periodLabel}). " +
            $"قيمة الحسم المتوقعة: {amountText}" +
            (pricingFound && chargeUnit != PricingChargeUnit.Flat ? $" — {calcText}" : string.Empty) +
            ". تأكد من رصيد المحفظة لتفادي تعليق الخدمة.";

        string detailedSummary =
            $"{reason} قيمة الحسم المتوقعة حالياً: {amountText}" +
            (pricingFound ? $" (الحسبة: {calcText})." : ".") +
            (walletBalance.HasValue ? $" رصيد المحفظة الحالي: {walletBalance.Value:N0} ل.س." : string.Empty);

        return new SubscriptionBillingNoticePreview
        {
            SubscriptionId = sub.Id,
            FeatureKey = sub.FeatureKey,
            ServiceName = serviceName,
            ServiceDescription = serviceDescription,
            BillingPeriod = sub.BillingPeriod,
            BillingPeriodLabel = periodLabel,
            DueAt = sub.ExpiresAt,
            ChargeUnit = chargeUnit,
            ChargeUnitLabel = unitLabel,
            UnitPriceSyp = unitPrice,
            Multiplier = multiplier,
            ChargeAmountSyp = chargeAmount,
            WalletBalanceSyp = walletBalance,
            PricingFound = pricingFound,
            Reason = reason,
            ShortMessage = shortMessage,
            DetailedSummary = detailedSummary
        };
    }

    public static IReadOnlyList<NotificationDetailFact> ToFacts(SubscriptionBillingNoticePreview preview)
    {
        List<NotificationDetailFact> facts =
        [
            new() { Label = "الخدمة", Value = preview.ServiceName },
            new() { Label = "سبب الحسم", Value = $"تجديد اشتراك دوري ({preview.BillingPeriodLabel})" },
            new() { Label = "تاريخ الاستحقاق", Value = preview.DueAt.ToString("yyyy/MM/dd HH:mm") },
            new()
            {
                Label = "قيمة الحسم",
                Value = preview.PricingFound
                    ? $"{preview.ChargeAmountSyp:N0} ل.س"
                    : "غير محددة — راجع التسعير"
            }
        ];

        if (preview.PricingFound)
        {
            facts.Add(new NotificationDetailFact
            {
                Label = "سعر الوحدة",
                Value = $"{preview.UnitPriceSyp:N0} ل.س"
            });
            facts.Add(new NotificationDetailFact
            {
                Label = "وحدة التسعير",
                Value = preview.ChargeUnitLabel
            });
            if (preview.ChargeUnit != PricingChargeUnit.Flat)
            {
                facts.Add(new NotificationDetailFact
                {
                    Label = "العدد المحتسب",
                    Value = preview.Multiplier.ToString("N0")
                });
            }
        }

        if (preview.WalletBalanceSyp.HasValue)
        {
            facts.Add(new NotificationDetailFact
            {
                Label = "رصيد المحفظة",
                Value = $"{preview.WalletBalanceSyp.Value:N0} ل.س"
            });
        }

        facts.Add(new NotificationDetailFact
        {
            Label = "وصف الخدمة",
            Value = preview.ServiceDescription
        });

        return facts;
    }

    private static DateTime SubtractPeriod(DateTime dt, PricingBillingPeriod p) => p switch
    {
        PricingBillingPeriod.Daily => dt.AddDays(-1),
        PricingBillingPeriod.Monthly => dt.AddMonths(-1),
        PricingBillingPeriod.Every3Months => dt.AddMonths(-3),
        PricingBillingPeriod.Every6Months => dt.AddMonths(-6),
        PricingBillingPeriod.Every12Months => dt.AddYears(-1),
        _ => dt
    };
}
