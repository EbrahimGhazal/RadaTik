using RadaTik.Helpers;
using RadaTik.Models.Business;

namespace RadaTik.Services.Payments.ShamCash;

/// <summary>بنود فاتورة التجديد: صافي الشركة + عمولة منصة رادتك (Gross-up على المشترك).</summary>
public sealed class ShamCashInvoiceLines
{
    public decimal CyclePrice { get; init; }
    public int BillableMonths { get; init; } = 1;
    public decimal RenewalNet { get; init; }
    public decimal PlatformFee { get; init; }
    public decimal Total { get; init; }
    public decimal PlatformFeePercent { get; init; }
    public bool HasPlatformFee { get; init; }
    public OverdueRenewalPolicy OverduePolicy { get; init; } = OverdueRenewalPolicy.PayArrears;
    public string PolicySummaryArabic { get; init; } = string.Empty;
    public IReadOnlyList<string> MonthNames { get; init; } = [];
    public string DisclosureArabic { get; init; } = ShamCashMerchantModel.SubscriberDisclosureArabic;

    public IReadOnlyList<ShamCashInvoiceLineItem> Items { get; init; } = [];
}

public sealed class ShamCashInvoiceLineItem
{
    public required string LabelArabic { get; init; }
    public required decimal Amount { get; init; }
    public required string Kind { get; init; }
}

public static class ShamCashInvoiceLineBuilder
{
    /// <summary>
    /// يحسب الإجمالي = (سعر الدورة × الأشهر) + عمولة المنصة.
    /// عمولة شام كاش للتاجر لا تُضاف هنا.
    /// </summary>
    public static ShamCashInvoiceLines Build(
        decimal cyclePrice,
        int billableMonths,
        decimal platformFeePercent,
        OverdueRenewalPolicy policy,
        IReadOnlyList<string>? monthNames = null)
    {
        int months = Math.Max(1, billableMonths);
        decimal cycle = Math.Round(Math.Max(0m, cyclePrice), 2, MidpointRounding.AwayFromZero);
        decimal net = Math.Round(cycle * months, 2, MidpointRounding.AwayFromZero);
        decimal percent = Math.Max(0m, platformFeePercent);
        decimal rawFee = net <= 0m || percent <= 0m ? 0m : net * (percent / 100m);
        decimal fee = WalletMath.CeilSyp(rawFee);
        decimal total = Math.Round(net + fee, 2, MidpointRounding.AwayFromZero);

        string monthsLabel = months == 1
            ? "شهر واحد"
            : $"{months} أشهر";
        string policyLabel = policy == OverdueRenewalPolicy.OneMonthOnly
            ? "سياسة الشركة: تجديد شهر واحد فقط"
            : "سياسة الشركة: تسديد المتأخرات كاملة";

        List<ShamCashInvoiceLineItem> items = [];
        if (months > 1 && cycle > 0m)
        {
            items.Add(new ShamCashInvoiceLineItem
            {
                Kind = "CyclePrice",
                LabelArabic = $"سعر الدورة × {monthsLabel}",
                Amount = net
            });
        }
        else
        {
            items.Add(new ShamCashInvoiceLineItem
            {
                Kind = "RenewalNet",
                LabelArabic = "قيمة تجديد الاشتراك (صافي الشركة)",
                Amount = net
            });
        }

        if (fee > 0m)
        {
            items.Add(new ShamCashInvoiceLineItem
            {
                Kind = "PlatformFee",
                LabelArabic = $"عمولة منصة رادتك ({percent:0.##}%)",
                Amount = fee
            });
        }

        items.Add(new ShamCashInvoiceLineItem
        {
            Kind = "Total",
            LabelArabic = "الإجمالي للدفع",
            Amount = total
        });

        return new ShamCashInvoiceLines
        {
            CyclePrice = cycle,
            BillableMonths = months,
            RenewalNet = net,
            PlatformFee = fee,
            Total = total,
            PlatformFeePercent = percent,
            HasPlatformFee = fee > 0m,
            OverduePolicy = policy,
            PolicySummaryArabic = policyLabel,
            MonthNames = monthNames ?? [],
            Items = items
        };
    }

    /// <summary>
    /// يمنع ازدواج عمولة التحصيل: إن وُجدت عمولة منصة على الفاتورة
    /// فلا تُستدعى <c>CollectionCommissionChargeService</c> لنفس العملية.
    /// </summary>
    public static bool ShouldSkipCollectionCommissionCharge(decimal platformFeeOnInvoice) =>
        platformFeeOnInvoice > 0m;
}
