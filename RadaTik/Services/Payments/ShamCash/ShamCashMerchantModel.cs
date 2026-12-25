namespace RadaTik.Services.Payments.ShamCash;

/// <summary>
/// نموذج التاجر المعتمد لمرحلة 1: حساب شام كاش = الجهة المتعاقدة (رادتك/سكاي بيم)،
/// والتحصيل لعدة شركات ISP يتم كتوزيع دفتري داخلي بعد نجاح الدفع.
/// تحصيل نيابة عن شركات متعددة على حساب تاجر واحد يتطلب موافقة شام كاش الخطية
/// (شروط الخدمة §5 و §6.5) — حتى ذلك الحين: Pilot على شركة واحدة أو ضمن نطاق الموافقة.
/// </summary>
public static class ShamCashMerchantModel
{
    public const string MerchantLegalName = "RadaTik / SkyBeam";

    public const string SettlementModeInternalLedger = "InternalLedgerSplit";

    /// <summary>
    /// عمولة شام كاش (0.5%) + الاشتراك الشهري تكلفة تاجر — لا تُعرض على المشترك
    /// ولا تُفرض باسم شام كاش.
    /// </summary>
    public const decimal ShamCashMerchantFeeRate = 0.005m;

    public const string SubscriberDisclosureArabic =
        "لا توجد عمولة شام كاش على المشترك؛ أي رسوم مزود الدفع تتحملها المنصة/الجهة المتعاقدة.";

    /// <summary>
    /// هل يُسمح بتحصيل هذه الشركة عبر حساب تاجر رادتك؟
    /// افتراضياً: Pilot على شركة واحدة، أو موافقة خطية متعددة الشركات.
    /// </summary>
    public static bool IsCompanyAllowedOnMerchantAccount(
        ShamCashEpayOptions options,
        int companyNetworkId)
    {
        if (options.WrittenMultiCompanyApprovalOnFile)
        {
            return true;
        }

        return options.PilotSingleCompanyNetworkId is int pilot &&
               pilot > 0 &&
               pilot == companyNetworkId;
    }
}
