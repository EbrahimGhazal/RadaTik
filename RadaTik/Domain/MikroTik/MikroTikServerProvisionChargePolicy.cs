using RadaTik.Constants;
using RadaTik.Domain.Common;
using RadaTik.Helpers;
using RadaTik.Models;

namespace RadaTik.Domain.MikroTik;

/// <summary>قرار فرض رسوم إنشاء سيرفر MikroTik إضافي (منطق نقي بدون DbContext).</summary>
public static class MikroTikServerProvisionChargePolicy
{
    public sealed record Decision(
        bool ShouldChargeNow,
        decimal OneTimeChargeAmountSyp,
        bool PricingConfigured);

    public static Decision Evaluate(
        int activeServersInCompanyScope,
        int freeInitialUnits,
        FeaturePricing? initialPricing,
        FeaturePricing? renewalPricing)
    {
        int free = Math.Max(0, freeInitialUnits);
        bool shouldChargeNow = activeServersInCompanyScope >= free;
        decimal amount = initialPricing != null
            ? WalletMath.CeilSyp(initialPricing.AmountSYP)
            : 0m;

        if (!shouldChargeNow)
        {
            return new Decision(false, 0m, PricingConfigured: true);
        }

        bool pricingOk =
            initialPricing != null
            && initialPricing.BillingPeriod == PricingBillingPeriod.OneTime
            && renewalPricing != null
            && renewalPricing.BillingPeriod != PricingBillingPeriod.OneTime;

        return new Decision(true, amount, pricingOk);
    }

    public static ServiceResult EnsureAffordable(decimal companyBalance, Decision decision)
    {
        if (!decision.ShouldChargeNow || decision.OneTimeChargeAmountSyp <= 0m)
        {
            return ServiceResult.Ok();
        }

        if (companyBalance < decision.OneTimeChargeAmountSyp)
        {
            return ServiceResult.Fail(AppMessages.InsufficientBalance);
        }

        return ServiceResult.Ok();
    }
}
