using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace RadaTik.Models.Regulatory;

/// <summary>سجل مشاهدة/تصدير حساب الهيئة الناظمة.</summary>
public class RegulatoryAccessAuditLog
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    [Required]
    public int CompanyNetworkId { get; set; }

    [StringLength(450)]
    public string? UserId { get; set; }

    [StringLength(256)]
    public string? UserName { get; set; }

    [StringLength(200)]
    public string Action { get; set; } = string.Empty;

    [StringLength(200)]
    public string? ResourceType { get; set; }

    [StringLength(100)]
    public string? ResourceId { get; set; }

    [StringLength(500)]
    public string? Path { get; set; }

    [StringLength(1000)]
    public string? Summary { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
