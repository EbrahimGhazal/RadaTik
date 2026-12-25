using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace RadaTik.Models;

public enum CompanyPriceOfferScenario
{
    NewSubscriber = 1,
    SpeedUpgrade = 2,
    EarlyRenewal = 3,
    SeasonalArea = 4,
    Retention = 5,
    UnifiedPrice = 6,
    StrategicVip = 7,
    OutageCompensation = 8
}

public enum CompanyPriceOfferStatus
{
    Draft = 0,
    Active = 1,
    Closed = 2
}

public enum CompanyPriceOfferPrimaryAction
{
    VipDiscount = 1,
    WalletTopUp = 2,
    ProfilePrice = 3
}

/// <summary>عرض أسعار تشغيلي لمدير الشركة مبني على قوالب السيناريوهات.</summary>
public class CompanyPriceOffer
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    [Required]
    public int CompanyNetworkId { get; set; }

    [ForeignKey(nameof(CompanyNetworkId))]
    public virtual Network? CompanyNetwork { get; set; }

    /// <summary>الشبكة التي تُطبَّق عليها الباقات/المشتركون (قد تكون فرعية).</summary>
    public int ScopeNetworkId { get; set; }

    public CompanyPriceOfferScenario Scenario { get; set; }

    [Required]
    [StringLength(120)]
    public string Title { get; set; } = string.Empty;

    public CompanyPriceOfferStatus Status { get; set; } = CompanyPriceOfferStatus.Draft;

    public DateTime? StartsOn { get; set; }

    public DateTime? EndsOn { get; set; }

    public decimal? DiscountPercent { get; set; }

    public decimal? FixedAmountSyp { get; set; }

    public decimal? UnifiedPriceSyp { get; set; }

    public bool UsePercentTopUp { get; set; }

    /// <summary>تخفيض نسبة من سعر كل باقة بدل سعر موحّد.</summary>
    public bool UsePercentPriceCut { get; set; }

    /// <summary>تطبيق الشحن على كل مشتركي الشبكة بدل قائمة محددة.</summary>
    public bool ApplyToAllClients { get; set; }

    /// <summary>نافذة الأيام لانتهاء الاشتراك (تجديد مبكر) أو حداثة الإنشاء.</summary>
    public int? ExpiryWindowDays { get; set; }

    /// <summary>وضع التنفيذ الفعلي عند التطبيق (قد يختلف عن الافتراضي للسيناريو).</summary>
    public CompanyPriceOfferPrimaryAction ActionMode { get; set; }

    public bool CreateSocialPost { get; set; } = true;

    [StringLength(160)]
    public string? SocialTopic { get; set; }

    [StringLength(400)]
    public string? SocialDetail { get; set; }

    [StringLength(200)]
    public string? Reason { get; set; }

    /// <summary>مسار صورة توضيحية للعرض (نسبي تحت wwwroot) لمساعدة المشترك.</summary>
    [StringLength(500)]
    public string? ImagePath { get; set; }

    /// <summary>JSON: [1,2,3]</summary>
    [StringLength(4000)]
    public string? ClientIdsJson { get; set; }

    /// <summary>JSON: [1,2,3]</summary>
    [StringLength(2000)]
    public string? ProfileIdsJson { get; set; }

    /// <summary>JSON: [{"id":1,"price":25000}] لاسترجاع الأسعار عند الإغلاق.</summary>
    public string? PreviousProfilePricesJson { get; set; }

    public int? SocialPostId { get; set; }

    [StringLength(1000)]
    public string? ResultSummary { get; set; }

    [Required]
    [StringLength(450)]
    public string CreatedByUserId { get; set; } = string.Empty;

    [StringLength(120)]
    public string? CreatedByDisplayName { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime? AppliedAtUtc { get; set; }

    public DateTime? ClosedAtUtc { get; set; }

    public bool RestoredPricesOnClose { get; set; }

    public bool UnsetVipOnClose { get; set; }

    /// <summary>لعرض الاشتراك الجديد: تطبيق تلقائي على كل مشترك يُنشأ أثناء فترة العرض.</summary>
    public bool AutoApplyToNewSubscribers { get; set; }

    /// <summary>عند الإغلاق التلقائي بعد EndsOn: استرجاع أسعار الباقات إن وُجدت لقطة.</summary>
    public bool AutoCloseRestorePrices { get; set; } = true;

    /// <summary>عند الإغلاق التلقائي: إلغاء VIP للمستهدفين (مناسب لاشتراك جديد/احتفاظ).</summary>
    public bool AutoCloseUnsetVip { get; set; }
}
