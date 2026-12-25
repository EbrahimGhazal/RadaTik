using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace RadaTik.Models;

/// <summary>سجل إيراد منصة رادتك (عمولة محصّلة من المشترك عبر Gross-up).</summary>
public class PlatformRevenueLedgerEntry
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    [Required]
    [Column(TypeName = "decimal(18,2)")]
    public decimal Amount { get; set; }

    [Required]
    public PricingCurrency Currency { get; set; } = PricingCurrency.SYP_New;

    [Required]
    [Column(TypeName = "decimal(18,2)")]
    public decimal PreviousBalance { get; set; }

    [Required]
    [Column(TypeName = "decimal(18,2)")]
    public decimal NewBalance { get; set; }

    public int? ClientPaymentIntentId { get; set; }

    [ForeignKey(nameof(ClientPaymentIntentId))]
    public virtual ClientPaymentIntent? ClientPaymentIntent { get; set; }

    [StringLength(120)]
    public string? ProviderTxnId { get; set; }

    [Required]
    [StringLength(60)]
    public string Source { get; set; } = "ShamCashApiGrossUp";

    [Required]
    [StringLength(450)]
    public string CreatedByUserId { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    [StringLength(1000)]
    public string? Notes { get; set; }
}
