using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace RadaTik.Models;

public enum SubscriberActivityChannel : byte
{
    App = 1,
    Internet = 2
}

/// <summary>
/// جلسة حضور مشترك: تطبيق (بوابة/SPA) أو إنترنت (PPPoE على السيرفر).
/// الجلسة المفتوحة يكون <see cref="EndedAtUtc"/> فارغاً.
/// </summary>
public sealed class SubscriberActivitySession
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public long Id { get; set; }

    public int ClientId { get; set; }

    public SubscriberActivityChannel Channel { get; set; }

    public DateTime StartedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime? EndedAtUtc { get; set; }

    [StringLength(32)]
    public string? Source { get; set; }

    [StringLength(450)]
    public string? ApplicationUserId { get; set; }

    public int? MikroTikServerId { get; set; }

    [StringLength(40)]
    public string? EndReason { get; set; }

    [StringLength(64)]
    public string? IpAddress { get; set; }

    [StringLength(256)]
    public string? UserAgent { get; set; }

    [ForeignKey(nameof(ClientId))]
    [ValidateNever]
    public Client? Client { get; set; }

    [ForeignKey(nameof(MikroTikServerId))]
    [ValidateNever]
    public MikroTikServer? MikroTikServer { get; set; }
}
