using System.ComponentModel.DataAnnotations;
using RadaTik.Models;

namespace RadaTik.ViewModels.CollectionPoint
{
    public class CollectionPointDashboardViewModel
    {
        public string? Query { get; set; }
        public int? NetworkId { get; set; }
        public string? NetworkName { get; set; }
        /// <summary>اسم الشركة (الشبكة الرئيسية إن وُجدت)</summary>
        public string? CompanyName { get; set; }
        public decimal AccountBalance { get; set; }
        public List<Client> Clients { get; set; } = [];
        public List<PaymentTransaction> RecentTransactions { get; set; } = [];
        /// <summary>قائمة الشبكات المتاحة لاختيار واحدة (لنقطة التحصيل)</summary>
        public List<RadaTik.Models.Network>? AvailableNetworks { get; set; }
        /// <summary>جميع الشبكات النشطة (للعرض ككروت)</summary>
        public List<NetworkCardItem> Networks { get; set; } = [];
        /// <summary>نقطة عامة تبحث عبر الشركات بعد كتابة 3 أحرف على الأقل.</summary>
        public bool IsPlatformWide { get; set; }
    }

    /// <summary>عنصر كرت شبكة للواجهة الرئيسية</summary>
    public class NetworkCardItem
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public string? LogoPath { get; set; }
        public string? Phone { get; set; }
    }

    /// <summary>نتيجة بحث مشترك لتسديد الفاتورة</summary>
    public class ClientSearchResultItem
    {
        public int Id { get; set; }
        public string UserName { get; set; } = "";
        public string FullName { get; set; } = "";
        public string SubscriberNumber { get; set; } = "";
        public string NetworkName { get; set; } = "";
        public string? PhoneNumber { get; set; }
        public string ProfileName { get; set; } = "";
        public decimal BasePrice { get; set; }
        public decimal CommissionAmount { get; set; }
        public decimal TotalPrice { get; set; }
        public int PendingMonths { get; set; }
        /// <summary>عدد الأشهر غير المجددة (0 إن لم ينتهِ الاشتراك).</summary>
        public int UnrenewedMonths { get; set; }
        /// <summary>أسماء الأشهر غير المجددة (شامية)، مفصولة بفاصلة عربية.</summary>
        public string UnrenewedMonthNames { get; set; } = "";
        /// <summary>حالة الحساب على MikroTik/النظام (مفعل/معطل) — ليست الاتصال الحي.</summary>
        public string? ConnectionStatus { get; set; }
        public bool AccountEnabled { get; set; }
        /// <summary>true إذا ظهرت جلسة PPPoE نشطة في اللقطة الحية.</summary>
        public bool IsLiveConnected { get; set; }
        /// <summary>هل توفّرت لقطة اتصال حيّة موثوقة.</summary>
        public bool LiveConnectionReady { get; set; }
        public string LiveConnectionLabel { get; set; } = "غير متاح";
        public DateTime? LastRenewalDate { get; set; }
        public decimal TotalAmountDue { get; set; }
        public PricingCurrency AccountCurrency { get; set; } = PricingCurrency.SYP_New;
        public decimal TotalAmountDuePointChargeSyp { get; set; }
        public decimal? ExchangeRate { get; set; }
        public decimal ProfileDownloadSpeed { get; set; }
        public string ProfileDownloadSpeedDisplay { get; set; } = "";
        /// <summary>true إذا جُدّد الاشتراك خلال الشهر التقويمي الحالي.</summary>
        public bool IsRenewedThisMonth { get; set; }
        /// <summary>منضم/حجز عرض أسعار من الشركة.</summary>
        public bool HasCompanyOfferEnrollment { get; set; }
        public bool IsJoinedCompanyOffer { get; set; }
        public string? CompanyOfferTitle { get; set; }
        public string? CompanyOfferStatusLabel { get; set; }
        public string? CompanyOfferMessage { get; set; }
    }

    /// <summary>سجل التحصيل (عرض + طباعة).</summary>
    public class CollectionPointHistoryViewModel
    {
        public string CollectionPointName { get; set; } = "";
        public DateTime PrintedAt { get; set; } = DateTime.Now;
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
        public decimal TotalWithoutTax { get; set; }
        public decimal TaxAmount { get; set; }
        public decimal TotalWithTax { get; set; }
        public int ResultCount { get; set; }
        public List<PaymentTransaction> Transactions { get; set; } = [];
        public List<CollectionPointHistoryPrintRow> PrintRows { get; set; } = [];

        public string PeriodLabel
        {
            get
            {
                if (From.HasValue && To.HasValue)
                {
                    return $"من {From:yyyy/MM/dd} إلى {To:yyyy/MM/dd}";
                }

                if (From.HasValue)
                {
                    return $"من {From:yyyy/MM/dd}";
                }

                if (To.HasValue)
                {
                    return $"حتى {To:yyyy/MM/dd}";
                }

                return "آخر العمليات";
            }
        }
    }

    public class CollectionPointHistoryPrintRow
    {
        public int Sequence { get; set; }
        public string FullName { get; set; } = "";
        public string PhoneNumber { get; set; } = "";
        public string ProfileSpeed { get; set; } = "";
        public decimal AmountPaid { get; set; }
        public DateTime PaymentDate { get; set; }
    }

    /// <summary>تقرير PDF لتحصيلات نقطة التحصيل حسب شركة واحدة.</summary>
    public class CollectionPointCompanyPdfExportViewModel
    {
        public string SiteName { get; set; } = "RADATIK";
        public string SiteLogoUrl { get; set; } = "";
        public string CompanyName { get; set; } = "";
        public string? CompanyLogoUrl { get; set; }
        public string? CompanyPhone { get; set; }
        public string CollectionPointName { get; set; } = "";
        public DateTime PrintedAt { get; set; } = DateTime.Now;
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
        public int NetworkId { get; set; }
        public int SubscriberCount { get; set; }
        public int OperationCount { get; set; }
        public decimal TotalAmount { get; set; }
        public decimal TotalCommission { get; set; }
        public decimal GrandTotal { get; set; }
        public string RangeKey { get; set; } = "month";
        public string SelectedOperationType { get; set; } = "";
        public List<CollectionPointCompanyPdfRow> Rows { get; set; } = [];

        public string PeriodLabel
        {
            get
            {
                if (string.Equals(RangeKey, "month", StringComparison.OrdinalIgnoreCase) && From.HasValue && To.HasValue)
                {
                    return $"من أول الشهر ({From:yyyy/MM/dd}) إلى اليوم ({To:yyyy/MM/dd})";
                }

                if (string.Equals(RangeKey, "today", StringComparison.OrdinalIgnoreCase) && To.HasValue)
                {
                    return $"اليوم ({To:yyyy/MM/dd})";
                }

                if (string.Equals(RangeKey, "last7", StringComparison.OrdinalIgnoreCase) && From.HasValue && To.HasValue)
                {
                    return $"آخر 7 أيام ({From:yyyy/MM/dd} → {To:yyyy/MM/dd})";
                }

                if (string.Equals(RangeKey, "last30", StringComparison.OrdinalIgnoreCase) && From.HasValue && To.HasValue)
                {
                    return $"آخر 30 يوماً ({From:yyyy/MM/dd} → {To:yyyy/MM/dd})";
                }

                if (From.HasValue && To.HasValue)
                {
                    return $"من {From:yyyy/MM/dd} إلى {To:yyyy/MM/dd}";
                }

                if (From.HasValue)
                {
                    return $"من {From:yyyy/MM/dd}";
                }

                if (To.HasValue)
                {
                    return $"حتى {To:yyyy/MM/dd}";
                }

                return "كل عمليات التحصيل المسجّلة";
            }
        }
    }

    public class CollectionPointCompanyPdfRow
    {
        public int Sequence { get; set; }
        public string FullName { get; set; } = "";
        public string PhoneNumber { get; set; } = "";
        public string AccountUserName { get; set; } = "";
        public decimal Amount { get; set; }
        public decimal Commission { get; set; }
        public decimal Total { get; set; }
        public DateTime PaymentDate { get; set; }
    }

    /// <summary>صفحة تفاصيل العميل من نقطة التحصيل: الشبكة، الباقات، الباقة الحالية، المبلغ الواجب، تسديد</summary>
    public class ClientDetailsForCollectionPointViewModel
    {
        public int ClientId { get; set; }
        public string? ClientName { get; set; }
        public string? ClientUserName { get; set; }
        public string? PhoneNumber { get; set; }
        public string? ResidenceAddress { get; set; }
        public decimal ClientBalance { get; set; }
        public PricingCurrency AccountCurrency { get; set; } = PricingCurrency.SYP_New;
        public bool RequiresExchange { get; set; }
        public decimal? DefaultExchangeRate { get; set; }
        /// <summary>المبلغ المستحق بعملة الحساب (شهر واحد أو أكثر عند التجديد).</summary>
        public decimal AmountDueAccount { get; set; }
        /// <summary>ما يُخصم من نقطة التحصيل بالليرة.</summary>
        public decimal AmountDuePointChargeSyp { get; set; }
        public int PendingRenewalMonths { get; set; } = 1;
        public int NetworkId { get; set; }
        public string? NetworkName { get; set; }
        public string? CompanyName { get; set; }
        public int CurrentProfileId { get; set; }
        public string? CurrentProfileName { get; set; }
        /// <summary>اسم السرعة الأساسية التي يُسعَّر التجديد عليها عندما تكون السرعة الحالية مؤقتة.</summary>
        public string? BillingProfileName { get; set; }
        public bool RenewalPricedOnBaseProfile { get; set; }
        public decimal CurrentProfilePrice { get; set; }
        public decimal CurrentBasePrice { get; set; }
        public decimal CurrentCommissionAmount { get; set; }
        /// <summary>أسعار الباقات المحددة من مدير الشبكة (البروفايلات المتاحة لهذه الشبكة)</summary>
        public List<ProfilePriceItem> ProfilePrices { get; set; } = [];
        /// <summary>المبلغ الواجب دفعه (عادة سعر الباقة الحالية)</summary>
        public decimal AmountDue { get; set; }
        public decimal CollectionPointBalance { get; set; }
        public DateTime? AccountExpirationDate { get; set; }
        public bool HasCompanyOfferEnrollment { get; set; }
        public bool IsJoinedCompanyOffer { get; set; }
        public bool IsScheduledCompanyOffer { get; set; }
        public string? CompanyOfferTitle { get; set; }
        public string? CompanyOfferStatusLabel { get; set; }
        public string? CompanyOfferMessage { get; set; }
    }

    public class ProfilePriceItem
    {
        public int ProfileId { get; set; }
        public string Name { get; set; } = null!;
        public string SpeedDisplay { get; set; } = "";
        public string DataLimitDisplay { get; set; } = "";
        public decimal Price { get; set; }
        public decimal CommissionAmount { get; set; }
        public decimal PriceWithVAT { get; set; }
    }

    public class ReceivePaymentViewModel
    {
        [Required]
        public int ClientId { get; set; }

        public string? ClientName { get; set; }
        public string? ClientUserName { get; set; }

        [Display(Name = "رصيد العميل الحالي")]
        public decimal CurrentClientBalance { get; set; }

        public PricingCurrency AccountCurrency { get; set; } = PricingCurrency.SYP_New;

        public bool RequiresExchange { get; set; }

        [Display(Name = "سعر الصرف (1$ = ل.س.ج)")]
        public decimal? ExchangeRate { get; set; }

        [Required(ErrorMessage = "المبلغ مطلوب")]
        [Display(Name = "المبلغ المستلم (ل.س.ج)")]
        [Range(0.01, 100000000, ErrorMessage = "المبلغ غير صحيح")]
        public decimal Amount { get; set; }

        [Display(Name = "ملاحظات")]
        [StringLength(500)]
        public string? Notes { get; set; }
    }
}

