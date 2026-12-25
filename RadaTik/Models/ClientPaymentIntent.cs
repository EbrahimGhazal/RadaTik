using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace RadaTik.Models;

public enum ClientPaymentIntentStatus
{
    [Display(Name = "بانتظار التحويل")]
    PendingCheckout = 1,

    [Display(Name = "بانتظار المراجعة")]
    AwaitingReview = 2,

    [Display(Name = "تمت التسوية")]
    Settled = 3,

    [Display(Name = "مرفوض")]
    Rejected = 4,

    [Display(Name = "منتهٍ")]
    Expired = 5,

    [Display(Name = "ملغى")]
    Cancelled = 6
}

public enum ClientPaymentIntentPurpose
{
    [Display(Name = "توزيع تلقائي ذكي")]
    AutoAllocate = 1,

    [Display(Name = "محفظة فقط")]
    WalletOnly = 2,

    [Display(Name = "تجديد فقط")]
    RenewOnly = 3,

    /// <summary>شحن محفظة صريح من بوابة المشترك (مبلغ حر).</summary>
    [Display(Name = "شحن محفظة")]
    WalletTopUp = 4
}

public enum ClientPaymentProvider
{
    [Display(Name = "شام كاش")]
    ShamCash = 1
}

public enum SmartPayAllocationPolicy
{
    [Display(Name = "توزيع تلقائي ذكي")]
    AutoAllocate = 1,

    [Display(Name = "محفظة فقط")]
    WalletOnly = 2
}

/// <summary>
/// نية دفع للمشترك (Pilot). المستفيد = ClientId لصاحب الجلسة، وليس حساب شام كاش الدافع.
/// </summary>
public class ClientPaymentIntent
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    [Required]
    [StringLength(32)]
    public string PublicCode { get; set; } = string.Empty;

    [Required]
    public int ClientId { get; set; }

    [ForeignKey(nameof(ClientId))]
    public virtual Client? Client { get; set; }

    [Required]
    public int NetworkId { get; set; }

    [ForeignKey(nameof(NetworkId))]
    public virtual Network? Network { get; set; }

    [Required]
    public ClientWalletTopUpRecipientTarget RecipientTarget { get; set; } =
        ClientWalletTopUpRecipientTarget.CompanyManager;

    public int? TargetCollectionPointAccountId { get; set; }

    [ForeignKey(nameof(TargetCollectionPointAccountId))]
    public virtual CollectionPointAccount? TargetCollectionPointAccount { get; set; }

    [Required]
    [Column(TypeName = "decimal(18,2)")]
    [Range(0.01, 100000000)]
    public decimal ExpectedAmount { get; set; }

    [Required]
    public PricingCurrency Currency { get; set; } = PricingCurrency.SYP_New;

    [Required]
    public ClientPaymentIntentPurpose Purpose { get; set; } = ClientPaymentIntentPurpose.AutoAllocate;

    [Required]
    public ClientPaymentIntentStatus Status { get; set; } = ClientPaymentIntentStatus.PendingCheckout;

    [Required]
    public ClientPaymentProvider Provider { get; set; } = ClientPaymentProvider.ShamCash;

    [StringLength(120)]
    public string? ProviderTxnId { get; set; }

    [StringLength(500)]
    public string? ReceiptImagePath { get; set; }

    /// <summary>ملاحظة اختيارية (مثلاً: دفع من حساب آخر).</summary>
    [StringLength(500)]
    public string? PayerNote { get; set; }

    [Required]
    [StringLength(64)]
    public string IdempotencyKey { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public DateTime ExpiresAt { get; set; }

    [Required]
    [StringLength(450)]
    public string CreatedByUserId { get; set; } = string.Empty;

    [ForeignKey(nameof(CreatedByUserId))]
    public virtual ApplicationUser? CreatedByUser { get; set; }

    public DateTime? ProofSubmittedAt { get; set; }

    public DateTime? SettledAt { get; set; }

    [StringLength(450)]
    public string? ProcessedByUserId { get; set; }

    [ForeignKey(nameof(ProcessedByUserId))]
    public virtual ApplicationUser? ProcessedByUser { get; set; }

    [StringLength(500)]
    public string? AdminNotes { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal AllocatedToSubscription { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal AllocatedToWallet { get; set; }

    public int CyclesApplied { get; set; }

    public DateTime? NewExpirationDate { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal? ConfirmedAmount { get; set; }

    /// <summary>قناة الدفع: ShamCash (يدوي) أو ShamCashApi.</summary>
    [StringLength(40)]
    public string ChannelKey { get; set; } = "ShamCash";

    /// <summary>صافي التجديد لمحفظة مدير الشركة (Gross-up).</summary>
    [Column(TypeName = "decimal(18,2)")]
    public decimal? RenewalNet { get; set; }

    /// <summary>عمولة منصة رادتك المحصّلة من المشترك (إيراد النظام).</summary>
    [Column(TypeName = "decimal(18,2)")]
    public decimal? PlatformFee { get; set; }

    /// <summary>رقم فاتورة شام كاش API (billNo).</summary>
    [StringLength(120)]
    public string? ProviderBillNo { get; set; }

    /// <summary>رابط الدفع من createBill.</summary>
    [StringLength(500)]
    public string? PaymentUrl { get; set; }

    /// <summary>
    /// عند true لا تُستدعى عمولة التحصيل من محفظة الشركة لنفس العملية
    /// (العمولة ظهرت مسبقاً على فاتورة المشترك).
    /// </summary>
    public bool SkipCollectionCommission { get; set; }

    /// <summary>عدد أشهر التجديد المحسوبة عند إنشاء فاتورة شام كاش API.</summary>
    public int? BillableMonths { get; set; }

    /// <summary>سعر دورة واحدة (بعد VIP/ضريبة) المخزّن لتسوية الدورات.</summary>
    [Column(TypeName = "decimal(18,2)")]
    public decimal? CyclePrice { get; set; }
}
