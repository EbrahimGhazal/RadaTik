using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using RadaTik.Models;

namespace RadaTik.Models.Business;

public class CompanyZakatPolicy
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    [Required]
    public int CompanyNetworkId { get; set; }

    /// <summary>true إذا فُعّلت الزكاة بأي عملة.</summary>
    public bool Enabled { get; set; }

    public bool EnabledSyp { get; set; }

    public bool EnabledUsd { get; set; }

    public CompanyZakatBasis Basis { get; set; } = CompanyZakatBasis.PercentOfNetProfit;

    /// <summary>قيمة/نسبة العملة الأساسية للتوافق مع الصفوف القديمة.</summary>
    [Column(TypeName = "decimal(18,4)")]
    public decimal AmountOrRate { get; set; }

    /// <summary>زكاة صافي أرباح ل.س (نسبة أو مبلغ حسب Basis).</summary>
    [Column(TypeName = "decimal(18,4)")]
    public decimal AmountOrRateSyp { get; set; }

    /// <summary>زكاة صافي أرباح $ (نسبة أو مبلغ حسب Basis).</summary>
    [Column(TypeName = "decimal(18,4)")]
    public decimal AmountOrRateUsd { get; set; }

    public CompanyZakatFrequency Frequency { get; set; } = CompanyZakatFrequency.Yearly;

    /// <summary>عملة الصف القديم — يُفضّل استخدام EnabledSyp/EnabledUsd.</summary>
    public PricingCurrency Currency { get; set; } = PricingCurrency.SYP_New;

    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public virtual Network? CompanyNetwork { get; set; }
}
