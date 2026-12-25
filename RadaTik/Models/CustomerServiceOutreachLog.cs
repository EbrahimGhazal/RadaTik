using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace RadaTik.Models;

public enum CustomerServiceOutreachKind : byte
{
    OfflineProactive = 1,
    DailySummary = 2
}

/// <summary>سجل لمنع تكرار الحملات الاستباقية لنفس المشترك في نفس اليوم.</summary>
public sealed class CustomerServiceOutreachLog
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    public int CompanyNetworkId { get; set; }

    public int? ClientId { get; set; }

    public int? ConversationId { get; set; }

    public CustomerServiceOutreachKind Kind { get; set; }

    [Column(TypeName = "date")]
    public DateTime DayUtc { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public bool Success { get; set; } = true;

    [StringLength(500)]
    public string? Note { get; set; }
}
