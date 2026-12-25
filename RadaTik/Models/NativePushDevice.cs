using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace RadaTik.Models;

/// <summary>جهاز أصلي مسجّل لاستقبال إشعارات FCM حتى عند إغلاق التطبيق.</summary>
public sealed class NativePushDevice
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    [Required]
    [StringLength(450)]
    public string UserId { get; set; } = string.Empty;

    [ForeignKey(nameof(UserId))]
    public ApplicationUser? User { get; set; }

    [Required]
    [StringLength(512)]
    public string Token { get; set; } = string.Empty;

    [Required]
    [StringLength(20)]
    public string Platform { get; set; } = "android";

    [Required]
    [StringLength(32)]
    public string AppKind { get; set; } = "client";

    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
