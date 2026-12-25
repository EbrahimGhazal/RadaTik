using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace RadaTik.Models;

public enum AiTechnicalReportPeriod : byte
{
    [Display(Name = "يومي")]
    Daily = 0,

    [Display(Name = "أسبوعي")]
    Weekly = 1,

    [Display(Name = "شهري")]
    Monthly = 2,

    [Display(Name = "حسب الطلب")]
    AdHoc = 3
}

public enum AiTechnicalReportStatus : byte
{
    [Display(Name = "مسودة")]
    Draft = 0,

    [Display(Name = "منشور")]
    Published = 1,

    [Display(Name = "مؤرشف")]
    Archived = 2
}

/// <summary>تقرير تقني صادر من قسم AI (ترافك/أبراج) مع بيانات مخططات.</summary>
public sealed class CustomerServiceAiTechnicalReport
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    public int NetworkId { get; set; }

    public int? CreatedByAiAgentId { get; set; }

    public int? ConversationId { get; set; }

    public AiTechnicalReportPeriod Period { get; set; } = AiTechnicalReportPeriod.Daily;

    public AiTechnicalReportStatus Status { get; set; } = AiTechnicalReportStatus.Published;

    [Required]
    [StringLength(200)]
    public string Title { get; set; } = string.Empty;

    [Required]
    [StringLength(8000)]
    public string SummaryArabic { get; set; } = string.Empty;

    /// <summary>JSON لمخطط Chart.js (labels + datasets).</summary>
    [Required]
    public string ChartJson { get; set; } = "{}";

    /// <summary>JSON لجدول الإحصاءات لكل سيرفر/برج (min/max/avg + عتبة مقترحة).</summary>
    [Required]
    public string StatsJson { get; set; } = "[]";

    public DateTime PeriodFromUtc { get; set; }

    public DateTime PeriodToUtc { get; set; }

    public int SampleCount { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    [ForeignKey(nameof(NetworkId))]
    [ValidateNever]
    public Network? Network { get; set; }

    [ForeignKey(nameof(CreatedByAiAgentId))]
    [ValidateNever]
    public NetworkCustomerServiceAiAgent? CreatedByAiAgent { get; set; }
}
