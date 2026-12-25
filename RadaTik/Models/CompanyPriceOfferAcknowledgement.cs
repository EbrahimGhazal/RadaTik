using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace RadaTik.Models;

public enum PriceOfferJoinFinanceStatus : byte
{
    None = 0,
    Scheduled = 1,
    Activating = 2,
    Charged = 3,
    Failed = 4,
    Cancelled = 5
}

/// <summary>تأكيد مشاهدة المشترك لعرض أسعار نشط + حالة الربط المالي للانضمام.</summary>
public class CompanyPriceOfferAcknowledgement
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    [Required]
    public int OfferId { get; set; }

    [ForeignKey(nameof(OfferId))]
    public virtual CompanyPriceOffer? Offer { get; set; }

    [Required]
    public int ClientId { get; set; }

    [ForeignKey(nameof(ClientId))]
    public virtual Client? Client { get; set; }

    public DateTime SeenAtUtc { get; set; } = DateTime.UtcNow;

    [StringLength(200)]
    public string? ConfirmedByUserId { get; set; }

    /// <summary>هل أكّد المشترك صراحة أنه شاهد العرض (وليس مجرد فتح الصفحة).</summary>
    public bool Confirmed { get; set; }

    /// <summary>وقت انضمام المشترك للعرض وخصم المبلغ من المحفظة.</summary>
    public DateTime? JoinedAtUtc { get; set; }

    [StringLength(80)]
    public string? JoinPaymentReference { get; set; }

    /// <summary>وقت حجز الانضمام (قبل الخصم) عند عدم كفاية الرصيد أو قبل بداية العرض.</summary>
    public DateTime? JoinScheduledAtUtc { get; set; }

    /// <summary>تاريخ تفعيل الحجز (عادة تاريخ بداية العرض).</summary>
    public DateTime? ScheduledActivateOn { get; set; }

    public PriceOfferJoinFinanceStatus JoinFinanceStatus { get; set; } = PriceOfferJoinFinanceStatus.None;

    /// <summary>المبلغ الملتقط عند الحجز/الانضمام — يُخصم لاحقاً كما هو.</summary>
    [Column(TypeName = "decimal(18,2)")]
    public decimal? QuotedAmountDue { get; set; }

    public PricingCurrency? QuotedCurrency { get; set; }

    public DateTime? QuotedAtUtc { get; set; }

    public int ActivationAttemptCount { get; set; }

    public DateTime? LastActivationAttemptUtc { get; set; }

    [StringLength(500)]
    public string? LastActivationError { get; set; }
}
