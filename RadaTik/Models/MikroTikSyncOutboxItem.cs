using System.ComponentModel.DataAnnotations;
using RadaTik.Services.MikroTikSync;

namespace RadaTik.Models;

/// <summary>
/// مهمة مزامنة MikroTik محفوظة في قاعدة البيانات حتى لا تضيع عند إعادة تشغيل التطبيق.
/// </summary>
public sealed class MikroTikSyncOutboxItem
{
    [Key]
    public long Id { get; set; }

    [MaxLength(32)]
    public string EntityType { get; set; } = null!;

    public int EntityId { get; set; }

    public MikroTikSyncAction Action { get; set; }

    public int? ServerId { get; set; }

    [MaxLength(128)]
    public string? UserName { get; set; }

    [MaxLength(128)]
    public string? ProfileName { get; set; }

    public MikroTikSyncOutboxStatus Status { get; set; } = MikroTikSyncOutboxStatus.Pending;

    public int AttemptCount { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime AvailableAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime? LockedUntilUtc { get; set; }

    public DateTime? CompletedAtUtc { get; set; }

    [MaxLength(1000)]
    public string? LastError { get; set; }
}

public enum MikroTikSyncOutboxStatus
{
    Pending = 0,
    Processing = 1,
    Succeeded = 2,
    Failed = 3
}
