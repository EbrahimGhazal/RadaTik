using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace RadaTik.Models;

public enum ClientTemporarySpeedStatus
{
    Active = 0,
    Reverted = 1,
    Cancelled = 2,
    Failed = 3
}

/// <summary>
/// جدولة سرعة مؤقتة: تطبيق بروفايل بديل ثم الرجوع تلقائياً للبروفايل الأصلي.
/// </summary>
public class ClientTemporarySpeedSchedule
{
    [Key]
    public int Id { get; set; }

    [Required]
    public int ClientId { get; set; }

    [Required]
    public int NetworkId { get; set; }

    [Required]
    public int OriginalProfileId { get; set; }

    [Required]
    public int TemporaryProfileId { get; set; }

    public DateTime StartsAt { get; set; } = DateTime.Now;

    public DateTime EndsAt { get; set; }

    public ClientTemporarySpeedStatus Status { get; set; } = ClientTemporarySpeedStatus.Active;

    [StringLength(450)]
    public string? CreatedByUserId { get; set; }

    [StringLength(500)]
    public string? Notes { get; set; }

    public DateTime? CompletedAt { get; set; }

    [StringLength(1000)]
    public string? LastError { get; set; }

    [ForeignKey(nameof(ClientId))]
    public virtual Client? Client { get; set; }

    [ForeignKey(nameof(OriginalProfileId))]
    public virtual Profile? OriginalProfile { get; set; }

    [ForeignKey(nameof(TemporaryProfileId))]
    public virtual Profile? TemporaryProfile { get; set; }

    [ForeignKey(nameof(CreatedByUserId))]
    public virtual ApplicationUser? CreatedBy { get; set; }
}
