using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using RadaTik.Models;

namespace RadaTik.Models.Business;

/// <summary>إقفال فترة محاسبية شهرية — يمنع ترحيل/تعديل قيود داخل الشهر المقفل.</summary>
public class AccountingPeriodClose
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    [Required]
    public int CompanyNetworkId { get; set; }

    [Required]
    public int Year { get; set; }

    /// <summary>1–12</summary>
    [Required]
    public int Month { get; set; }

    public DateTime ClosedAtUtc { get; set; } = DateTime.UtcNow;

    [MaxLength(450)]
    public string? ClosedByUserId { get; set; }

    [MaxLength(250)]
    public string? Notes { get; set; }

    public virtual Network? CompanyNetwork { get; set; }
    public virtual ApplicationUser? ClosedByUser { get; set; }
}
