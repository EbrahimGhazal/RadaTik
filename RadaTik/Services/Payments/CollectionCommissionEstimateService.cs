using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services.PricingPolicies;

namespace RadaTik.Services.Payments;

public sealed class CollectionCommissionEstimate
{
    public bool HasPricing { get; init; }
    public decimal Percent { get; init; }
    public decimal EstimatedFeeSyp { get; init; }
    public string SummaryArabic { get; init; } = "";
}

public interface ICollectionCommissionEstimateService
{
    Task<CollectionCommissionEstimate> EstimateAsync(decimal grossAmountSyp, CancellationToken ct = default);

    CollectionCommissionEstimate DescribeForPurpose(
        CollectionCommissionEstimate baseEstimate,
        ClientPaymentIntentPurpose purpose,
        decimal referenceAmountSyp);
}

public sealed class CollectionCommissionEstimateService(
    ApplicationDbContext db,
    ICollectionCommissionPricingResolver pricingResolver) : ICollectionCommissionEstimateService
{
    public async Task<CollectionCommissionEstimate> EstimateAsync(
        decimal grossAmountSyp,
        CancellationToken ct = default)
    {
        FeaturePricing? pricing = await db.FeaturePricings
            .AsNoTracking()
            .Where(p =>
                p.IsActive &&
                p.FeatureKey == FeatureKeys.CollectionCommission &&
                p.ChargeUnit == PricingChargeUnit.PercentOfCollectedAmount)
            .OrderByDescending(p => p.Id)
            .FirstOrDefaultAsync(ct);

        if (pricing == null || pricing.AmountSYP <= 0m)
        {
            return new CollectionCommissionEstimate
            {
                HasPricing = false,
                SummaryArabic = "لا توجد عمولة تحصيل مفعّلة حالياً."
            };
        }

        CollectionCommissionPricingComputation computation =
            pricingResolver.Resolve(pricing, Math.Max(0m, grossAmountSyp));
        if (!computation.IsSupported)
        {
            return new CollectionCommissionEstimate
            {
                HasPricing = false,
                SummaryArabic = "تسعير عمولة التحصيل غير مدعوم للعرض."
            };
        }

        return new CollectionCommissionEstimate
        {
            HasPricing = true,
            Percent = computation.PercentValue,
            EstimatedFeeSyp = computation.FeeAmountSyp,
            SummaryArabic =
                $"عمولة التحصيل تقريباً {computation.FeeAmountSyp:N0} ل.س ({computation.PercentValue:0.##}%)."
        };
    }

    public CollectionCommissionEstimate DescribeForPurpose(
        CollectionCommissionEstimate baseEstimate,
        ClientPaymentIntentPurpose purpose,
        decimal referenceAmountSyp)
    {
        bool walletOnly = purpose is ClientPaymentIntentPurpose.WalletOnly
            or ClientPaymentIntentPurpose.WalletTopUp;

        if (walletOnly)
        {
            return new CollectionCommissionEstimate
            {
                HasPricing = baseEstimate.HasPricing,
                Percent = baseEstimate.Percent,
                EstimatedFeeSyp = 0m,
                SummaryArabic = baseEstimate.HasPricing
                    ? $"عمولة التحصيل {baseEstimate.Percent:0.##}% تُحسب لاحقاً عند التجديد (ليس عند شحن المحفظة)."
                    : "لا توجد عمولة تحصيل مفعّلة حالياً."
            };
        }

        if (!baseEstimate.HasPricing)
        {
            return baseEstimate;
        }

        decimal gross = Math.Max(0m, referenceAmountSyp);
        decimal rawFee = gross <= 0m ? 0m : gross * (baseEstimate.Percent / 100m);
        decimal fee = WalletMath.CeilSyp(rawFee);

        return new CollectionCommissionEstimate
        {
            HasPricing = true,
            Percent = baseEstimate.Percent,
            EstimatedFeeSyp = fee,
            SummaryArabic =
                $"عند التجديد تُخصم تقريباً {fee:N0} ل.س ({baseEstimate.Percent:0.##}%) من محفظة الشركة."
        };
    }
}
