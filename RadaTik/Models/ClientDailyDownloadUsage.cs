using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace RadaTik.Models;

/// <summary>
/// حجم التحميل التراكمي للمشترك خلال يوم تقويمي (توقيت دمشق).
/// </summary>
public class ClientDailyDownloadUsage
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public long Id { get; set; }

    [Required]
    public int ClientId { get; set; }

    [ForeignKey(nameof(ClientId))]
    public virtual Client? Client { get; set; }

    /// <summary>مفتاح اليوم بصيغة yyyy-MM-dd حسب توقيت دمشق.</summary>
    [Required]
    [StringLength(10)]
    public string DayKey { get; set; } = string.Empty;

    [Required]
    public long DownloadBytes { get; set; }

    public long? LastObservedRxBytes { get; set; }

    public DateTime? LastObservedAtUtc { get; set; }

    [Required]
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    [Required]
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
