using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace RadaTik.Models;

public enum AiWorkReportPeriod : byte
{
    [Display(Name = "يومي")]
    Daily = 0,

    [Display(Name = "أسبوعي")]
    Weekly = 1,

    [Display(Name = "شهري")]
    Monthly = 2
}

/// <summary>تنبيه تقاعس موظف AI ليوم محلي واحد.</summary>
public sealed class CustomerServiceAiSlackAlert
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    public int NetworkId { get; set; }

    public int AiAgentId { get; set; }

    [Column(TypeName = "date")]
    public DateTime DayLocal { get; set; }

    [Required]
    [StringLength(500)]
    public string ReasonArabic { get; set; } = string.Empty;

    public DateTime NotifiedAtUtc { get; set; } = DateTime.UtcNow;

    [ForeignKey(nameof(NetworkId))]
    [ValidateNever]
    public Network? Network { get; set; }

    [ForeignKey(nameof(AiAgentId))]
    [ValidateNever]
    public NetworkCustomerServiceAiAgent? AiAgent { get; set; }
}

/// <summary>أرشيف تقرير سير عمل طلبه المدير.</summary>
public sealed class CustomerServiceAiWorkReport
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    public int NetworkId { get; set; }

    public int? AiAgentId { get; set; }

    public AiWorkReportPeriod Period { get; set; }

    [Required]
    [StringLength(200)]
    public string Title { get; set; } = string.Empty;

    [Required]
    public string SummaryArabic { get; set; } = string.Empty;

    [Required]
    public string PayloadJson { get; set; } = "{}";

    public DateTime PeriodFromLocal { get; set; }

    public DateTime PeriodToLocal { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    [StringLength(450)]
    public string? CreatedByUserId { get; set; }

    [ForeignKey(nameof(NetworkId))]
    [ValidateNever]
    public Network? Network { get; set; }

    [ForeignKey(nameof(AiAgentId))]
    [ValidateNever]
    public NetworkCustomerServiceAiAgent? AiAgent { get; set; }
}
