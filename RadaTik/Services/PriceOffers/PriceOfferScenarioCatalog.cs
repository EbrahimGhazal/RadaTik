using RadaTik.Models;

namespace RadaTik.Services.PriceOffers;

public enum PriceOfferClientFilterMode
{
    None = 0,
    RecentCreated = 1,
    ExpiringSoon = 2,
    PreferNonVip = 3,
    PreferVip = 4
}

public sealed record PriceOfferScenarioTemplate(
    CompanyPriceOfferScenario Scenario,
    string Key,
    string TitleAr,
    string GoalAr,
    string AudienceAr,
    CompanyPriceOfferPrimaryAction PrimaryAction,
    bool NeedsClients,
    bool NeedsProfiles,
    bool SupportsPercent,
    bool SupportsFixedAmount,
    bool SupportsUnifiedPrice,
    bool SupportsPercentPriceCut,
    bool SupportsVipMode,
    bool SupportsTopUpMode,
    bool SupportsProfileMode,
    bool SupportsApplyToAll,
    PriceOfferClientFilterMode ClientFilter,
    int? DefaultExpiryWindowDays,
    decimal DefaultPercent,
    decimal? DefaultFixedAmountSyp,
    string DefaultSocialTopic,
    string DefaultSocialDetail,
    string DefaultReason,
    string SuccessMetricAr,
    string ClientListHintAr,
    IReadOnlyList<string> StepsAr);

public static class PriceOfferScenarioCatalog
{
    public static IReadOnlyList<PriceOfferScenarioTemplate> All { get; } =
    [
        new(
            CompanyPriceOfferScenario.NewSubscriber,
            "new-subscriber",
            "عرض اشتراك جديد (أول شهر)",
            "جذب مشتركين جدد وتقليل حاجز السعر في الشهر الأول",
            "مشتركون جُدّد خلال فترة الحملة",
            CompanyPriceOfferPrimaryAction.VipDiscount,
            NeedsClients: true,
            NeedsProfiles: false,
            SupportsPercent: true,
            SupportsFixedAmount: true,
            SupportsUnifiedPrice: false,
            SupportsPercentPriceCut: false,
            SupportsVipMode: true,
            SupportsTopUpMode: true,
            SupportsProfileMode: false,
            SupportsApplyToAll: false,
            ClientFilter: PriceOfferClientFilterMode.RecentCreated,
            DefaultExpiryWindowDays: 30,
            DefaultPercent: 20m,
            DefaultFixedAmountSyp: null,
            DefaultSocialTopic: "عرض خاص للمشتركين الجدد",
            DefaultSocialDetail: "خصم 20% لأول شهر على الاشتراك",
            DefaultReason: "عرض اشتراك جديد — أول شهر",
            SuccessMetricAr: "عدد المشتركين الجدد خلال فترة العرض",
            ClientListHintAr: "يُعرض أحدث المشتركين خلال آخر 30 يوماً. اختر من انضمّوا ضمن الحملة.",
            StepsAr:
            [
                "حدّد مدة العرض وسبب التغيير.",
                "اختر آلية التنفيذ: خصم VIP مؤقت أو شحن رصيد لمرة واحدة.",
                "حدّد المشتركين الجدد المستهدفين.",
                "أنشئ منشور Offer ثم طبّق العرض.",
                "بعد أول تجديد ناجح أغلق العرض وألغِ VIP إن لزم."
            ]),

        new(
            CompanyPriceOfferScenario.SpeedUpgrade,
            "speed-upgrade",
            "عرض ترقية سرعة",
            "رفع متوسط الإيراد وتقليل شكاوى البطء",
            "مشتركو باقة أدنى / باقات الترقية المستهدفة",
            CompanyPriceOfferPrimaryAction.ProfilePrice,
            NeedsClients: false,
            NeedsProfiles: true,
            SupportsPercent: true,
            SupportsFixedAmount: false,
            SupportsUnifiedPrice: true,
            SupportsPercentPriceCut: true,
            SupportsVipMode: true,
            SupportsTopUpMode: false,
            SupportsProfileMode: true,
            SupportsApplyToAll: false,
            ClientFilter: PriceOfferClientFilterMode.PreferNonVip,
            DefaultExpiryWindowDays: null,
            DefaultPercent: 15m,
            DefaultFixedAmountSyp: null,
            DefaultSocialTopic: "عرض ترقية السرعة",
            DefaultSocialDetail: "رقِّ باقتك بسعر مخفّض خلال فترة العرض",
            DefaultReason: "عرض ترقية سرعة — حملة مؤقتة",
            SuccessMetricAr: "عدد الترقيات المنفّذة خلال الحملة",
            ClientListHintAr: "عند اختيار مسار VIP للمرقّين حدّد المشتركين يدوياً. لمسار الأسعار حدّد باقات الهدف.",
            StepsAr:
            [
                "اختر مسار التنفيذ: تخفيض سعر باقات الهدف أو خصم VIP على من يرقّون.",
                "إن اخترت الأسعار: حدّد الباقات ثم سعراً موحّداً أو نسبة تخفيض.",
                "إن اخترت VIP: حدّد المشتركين ونسبة الحسم.",
                "انشر Offer يوضح الباقة المصدر/الهدف.",
                "عند الإغلاق استرجع أسعار الباقات إن كانت قد تغيّرت."
            ]),

        new(
            CompanyPriceOfferScenario.EarlyRenewal,
            "early-renewal",
            "عرض تجديد مبكر / ولاء",
            "تقليل الانقطاع قبل انتهاء الاشتراك",
            "مشتركون ينتهي اشتراكهم خلال نافذة زمنية قصيرة",
            CompanyPriceOfferPrimaryAction.WalletTopUp,
            NeedsClients: true,
            NeedsProfiles: false,
            SupportsPercent: true,
            SupportsFixedAmount: true,
            SupportsUnifiedPrice: false,
            SupportsPercentPriceCut: false,
            SupportsVipMode: false,
            SupportsTopUpMode: true,
            SupportsProfileMode: false,
            SupportsApplyToAll: false,
            ClientFilter: PriceOfferClientFilterMode.ExpiringSoon,
            DefaultExpiryWindowDays: 14,
            DefaultPercent: 10m,
            DefaultFixedAmountSyp: null,
            DefaultSocialTopic: "عرض تجديد مبكر",
            DefaultSocialDetail: "جدّد خلال الأسبوع واحصل على رصيد إضافي",
            DefaultReason: "ولاء تجديد مبكر — دفعة واحدة",
            SuccessMetricAr: "نسبة التجديد قبل تاريخ الانتهاء",
            ClientListHintAr: "تُعرض قائمة من ينتهي اشتراكهم خلال نافذة الأيام المحددة.",
            StepsAr:
            [
                "اضبط نافذة الأيام قبل الانتهاء (افتراضي 14).",
                "راجع القائمة وحدّد من جدّدوا أو سيجدّدون مبكراً.",
                "اختر شحن نسبة من الباقة أو مبلغاً ثابتاً.",
                "أعلن العرض بمنشور Offer.",
                "طبّق الشحن مرة واحدة دون VIP دائم."
            ]),

        new(
            CompanyPriceOfferScenario.SeasonalArea,
            "seasonal-area",
            "عرض موسمي / حملة منطقة",
            "تنمية قطاع أو حي ضعيف الانتشار",
            "شبكة فرعية / مرسل / منطقة واحدة",
            CompanyPriceOfferPrimaryAction.ProfilePrice,
            NeedsClients: false,
            NeedsProfiles: true,
            SupportsPercent: true,
            SupportsFixedAmount: false,
            SupportsUnifiedPrice: true,
            SupportsPercentPriceCut: true,
            SupportsVipMode: false,
            SupportsTopUpMode: false,
            SupportsProfileMode: true,
            SupportsApplyToAll: false,
            ClientFilter: PriceOfferClientFilterMode.None,
            DefaultExpiryWindowDays: null,
            DefaultPercent: 15m,
            DefaultFixedAmountSyp: null,
            DefaultSocialTopic: "عرض خاص لمنطقتك",
            DefaultSocialDetail: "باقات مخفّضة لفترة محدودة في المنطقة المستهدفة",
            DefaultReason: "حملة منطقة موسمية",
            SuccessMetricAr: "مشتركون جدد أو ترقيات داخل المنطقة",
            ClientListHintAr: "تأكد أنك على الشبكة/المنطقة الصحيحة قبل تعديل أسعار الباقات.",
            StepsAr:
            [
                "اختر شبكة المنطقة المستهدفة من مبدّل الشبكة.",
                "حدّد السرعات المشمولة في الحملة.",
                "طبّق سعراً موحّداً أو نسبة تخفيض على الأسعار الحالية.",
                "انشر Offer يذكر المنطقة والتواريخ.",
                "عند الانتهاء أغلق العرض مع استرجاع الأسعار."
            ]),

        new(
            CompanyPriceOfferScenario.Retention,
            "retention",
            "عرض الاحتفاظ (منع التسرب)",
            "إبقاء مشترك يهدد بالإلغاء",
            "مشترك واحد أو مجموعة صغيرة",
            CompanyPriceOfferPrimaryAction.VipDiscount,
            NeedsClients: true,
            NeedsProfiles: false,
            SupportsPercent: true,
            SupportsFixedAmount: false,
            SupportsUnifiedPrice: false,
            SupportsPercentPriceCut: false,
            SupportsVipMode: true,
            SupportsTopUpMode: false,
            SupportsProfileMode: false,
            SupportsApplyToAll: false,
            ClientFilter: PriceOfferClientFilterMode.PreferNonVip,
            DefaultExpiryWindowDays: null,
            DefaultPercent: 15m,
            DefaultFixedAmountSyp: null,
            DefaultSocialTopic: "عرض احتفاظ خاص",
            DefaultSocialDetail: "خصم مخصص للحفاظ على اشتراكك",
            DefaultReason: "احتفاظ — مراجعة بعد شهرين",
            SuccessMetricAr: "استمرار الاشتراك بعد فترة العرض",
            ClientListHintAr: "اختيار فردي أو مجموعة صغيرة فقط. وثّق السبب في الملاحظة.",
            StepsAr:
            [
                "حدّد المشترك/المشتركين المعرّضين للإلغاء.",
                "عيّن نسبة خصم VIP مناسبة (10–30%).",
                "اكتب سبب الاحتفاظ وتاريخ المراجعة في الملاحظة.",
                "يمكن إنشاء منشور داخلي اختياري.",
                "عند انتهاء المدة أغلق العرض وألغِ VIP."
            ]),

        new(
            CompanyPriceOfferScenario.UnifiedPrice,
            "unified-price",
            "باقة ترويجية بسعر موحّد",
            "تبسيط الرسالة التسويقية بسعر واحد لسرعات مختارة",
            "مجموعة سرعات محددة",
            CompanyPriceOfferPrimaryAction.ProfilePrice,
            NeedsClients: false,
            NeedsProfiles: true,
            SupportsPercent: false,
            SupportsFixedAmount: false,
            SupportsUnifiedPrice: true,
            SupportsPercentPriceCut: false,
            SupportsVipMode: false,
            SupportsTopUpMode: false,
            SupportsProfileMode: true,
            SupportsApplyToAll: false,
            ClientFilter: PriceOfferClientFilterMode.None,
            DefaultExpiryWindowDays: null,
            DefaultPercent: 0m,
            DefaultFixedAmountSyp: null,
            DefaultSocialTopic: "باقات بسعر موحّد",
            DefaultSocialDetail: "سرعات مختارة بسعر واحد هذا الأسبوع",
            DefaultReason: "سعر موحّد ترويجي — أسبوع الحملة",
            SuccessMetricAr: "الاشتراكات/الترقيات على السرعات المشمولة",
            ClientListHintAr: "سجّل الأسعار الحالية ذهنياً قبل التطبيق؛ الاسترجاع متاح عند الإغلاق.",
            StepsAr:
            [
                "حدّد الباقات المشمولة فقط.",
                "أدخل السعر الموحّد بالليرة.",
                "اكتب سبب الحملة وتواريخها.",
                "أنشئ منشور Offer بالسعر الموحّد.",
                "عند انتهاء الأسبوع أغلق مع استرجاع الأسعار."
            ]),

        new(
            CompanyPriceOfferScenario.StrategicVip,
            "strategic-vip",
            "عرض VIP للعملاء الاستراتيجيين",
            "تمييز الشركات والنقاط الحساسة",
            "قائمة مشتركي VIP أو حسابات حساسة",
            CompanyPriceOfferPrimaryAction.VipDiscount,
            NeedsClients: true,
            NeedsProfiles: false,
            SupportsPercent: true,
            SupportsFixedAmount: false,
            SupportsUnifiedPrice: false,
            SupportsPercentPriceCut: false,
            SupportsVipMode: true,
            SupportsTopUpMode: false,
            SupportsProfileMode: false,
            SupportsApplyToAll: false,
            ClientFilter: PriceOfferClientFilterMode.PreferVip,
            DefaultExpiryWindowDays: null,
            DefaultPercent: 10m,
            DefaultFixedAmountSyp: null,
            DefaultSocialTopic: "ميزة VIP للشركاء",
            DefaultSocialDetail: "خصم خاص للحسابات الاستراتيجية",
            DefaultReason: "استراتيجي / نقطة حساسة",
            SuccessMetricAr: "استقرار تجديد الحسابات الحساسة",
            ClientListHintAr: "تظهر حسابات VIP أولاً ثم بقية المشتركين لاختيار الحسابات الحساسة.",
            StepsAr:
            [
                "حدّد الحسابات الاستراتيجية.",
                "عيّن نسبة حسم VIP ثابتة.",
                "وثّق الدور الاستراتيجي في الملاحظة.",
                "منشور Offer اختياري للشركاء.",
                "راجع قائمة VIP دورياً وأغلق/ألغِ عند زوال الحاجة."
            ]),

        new(
            CompanyPriceOfferScenario.OutageCompensation,
            "outage-compensation",
            "عرض تعويضي بعد عطل واسع",
            "استعادة الثقة بعد انقطاع خدمة",
            "مشتركو الشبكة/القطاع المتأثر",
            CompanyPriceOfferPrimaryAction.WalletTopUp,
            NeedsClients: true,
            NeedsProfiles: false,
            SupportsPercent: true,
            SupportsFixedAmount: true,
            SupportsUnifiedPrice: false,
            SupportsPercentPriceCut: false,
            SupportsVipMode: false,
            SupportsTopUpMode: true,
            SupportsProfileMode: false,
            SupportsApplyToAll: true,
            ClientFilter: PriceOfferClientFilterMode.None,
            DefaultExpiryWindowDays: null,
            DefaultPercent: 10m,
            DefaultFixedAmountSyp: null,
            DefaultSocialTopic: "تعويض بعد انقطاع الخدمة",
            DefaultSocialDetail: "أضفنا رصيداً تعويضياً للمشتركين المتأثرين",
            DefaultReason: "تعويض عطل",
            SuccessMetricAr: "انخفاض الشكاوى واستمرار التجديد",
            ClientListHintAr: "يمكن التطبيق على المحددين أو على جميع مشتركي الشبكة الحالية.",
            StepsAr:
            [
                "حدّد المتأثرين بدقة أو فعّل «كل مشتركي الشبكة».",
                "قدّر التكلفة قبل التنفيذ (نسبة أو مبلغ ثابت).",
                "اكتب ملاحظة العطل والتاريخ.",
                "أنشئ منشوراً توضيحياً مختصراً.",
                "طبّق الشحن مرة واحدة دون تخفيض دائم لأسعار الباقات."
            ])
    ];

    public static PriceOfferScenarioTemplate? Get(CompanyPriceOfferScenario scenario) =>
        All.FirstOrDefault(x => x.Scenario == scenario);

    public static PriceOfferScenarioTemplate? GetByKey(string? key) =>
        string.IsNullOrWhiteSpace(key)
            ? null
            : All.FirstOrDefault(x => string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase));

    public static string TitleAr(CompanyPriceOfferScenario scenario) =>
        Get(scenario)?.TitleAr ?? scenario.ToString();

    public static string StatusAr(CompanyPriceOfferStatus status) => status switch
    {
        CompanyPriceOfferStatus.Draft => "مسودة",
        CompanyPriceOfferStatus.Active => "نشط",
        CompanyPriceOfferStatus.Closed => "مغلق",
        _ => status.ToString()
    };

    public static string ActionModeAr(CompanyPriceOfferPrimaryAction action) => action switch
    {
        CompanyPriceOfferPrimaryAction.VipDiscount => "خصم VIP",
        CompanyPriceOfferPrimaryAction.WalletTopUp => "شحن رصيد",
        CompanyPriceOfferPrimaryAction.ProfilePrice => "تعديل أسعار الباقات",
        _ => action.ToString()
    };

    public static CompanyPriceOfferPrimaryAction ResolveAction(
        PriceOfferScenarioTemplate template,
        CompanyPriceOfferPrimaryAction? selectedMode)
    {
        if (selectedMode is CompanyPriceOfferPrimaryAction.VipDiscount && template.SupportsVipMode)
        {
            return CompanyPriceOfferPrimaryAction.VipDiscount;
        }

        if (selectedMode is CompanyPriceOfferPrimaryAction.WalletTopUp && template.SupportsTopUpMode)
        {
            return CompanyPriceOfferPrimaryAction.WalletTopUp;
        }

        if (selectedMode is CompanyPriceOfferPrimaryAction.ProfilePrice && template.SupportsProfileMode)
        {
            return CompanyPriceOfferPrimaryAction.ProfilePrice;
        }

        return template.PrimaryAction;
    }
}
