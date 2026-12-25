using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace RadaTik.Models;

/// <summary>
/// حجم التحميل التراكمي للمشترك خلال شهر تقويمي (توقيت دمشق)، يُصفَّر تلقائياً بإنشاء صف شهر جديد في 1 كل شهر.
/// </summary>
public class ClientMonthlyDownloadUsage
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public long Id { get; set; }

    [Required]
    public int ClientId { get; set; }

    [ForeignKey(nameof(ClientId))]
    public virtual Client? Client { get; set; }

    /// <summary>مفتاح الشهر بصيغة yyyy-MM حسب توقيت دمشق.</summary>
    [Required]
    [StringLength(7)]
    public string MonthKey { get; set; } = string.Empty;

    [Required]
    public long DownloadBytes { get; set; }

    public long? LastObservedRxBytes { get; set; }

    public DateTime? LastObservedAtUtc { get; set; }

    [Required]
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    [Required]
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
