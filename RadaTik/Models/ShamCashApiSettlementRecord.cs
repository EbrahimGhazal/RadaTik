using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace RadaTik.Models;

public enum ShamCashApiSettlementStatus
{
    Pending = 1,
    Settled = 2,
    Expired = 3,
    FailedPartial = 4
}

/// <summary>
/// سجل تسوية شام كاش API للتدقيق ≥ 5 سنوات: فاتورة + توزيع شركة/نظام.
/// </summary>
public class ShamCashApiSettlementRecord
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    [Required]
    public int ClientPaymentIntentId { get; set; }

    [ForeignKey(nameof(ClientPaymentIntentId))]
    public virtual ClientPaymentIntent? ClientPaymentIntent { get; set; }

    [Required]
    public int CompanyNetworkId { get; set; }

    [ForeignKey(nameof(CompanyNetworkId))]
    public virtual Network? CompanyNetwork { get; set; }

    [Required]
    [StringLength(120)]
    public string ProviderBillNo { get; set; } = string.Empty;

    [StringLength(120)]
    public string? ProviderTxnId { get; set; }

    [Required]
    [Column(TypeName = "decimal(18,2)")]
    public decimal RenewalNet { get; set; }

    [Required]
    [Column(TypeName = "decimal(18,2)")]
    public decimal PlatformFee { get; set; }

    [Required]
    [Column(TypeName = "decimal(18,2)")]
    public decimal TotalPaid { get; set; }

    [Required]
    public PricingCurrency Currency { get; set; } = PricingCurrency.SYP_New;

    public int? CompanyWalletTransactionId { get; set; }

    public int? PlatformRevenueLedgerEntryId { get; set; }

    [ForeignKey(nameof(PlatformRevenueLedgerEntryId))]
    public virtual PlatformRevenueLedgerEntry? PlatformRevenueLedgerEntry { get; set; }

    [Required]
    public ShamCashApiSettlementStatus Status { get; set; } = ShamCashApiSettlementStatus.Pending;

    /// <summary>حمولة webhook/استعلام للمطابقة (بدون مفاتيح).</summary>
    public string? RawEventJson { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public DateTime? SettledAt { get; set; }

    [StringLength(500)]
    public string? Notes { get; set; }
}
