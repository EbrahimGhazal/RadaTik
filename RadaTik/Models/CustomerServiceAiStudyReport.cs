using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace RadaTik.Models;

public enum AiStudyReportPeriod : byte
{
    [Display(Name = "يومي")]
    Daily = 0,

    [Display(Name = "أسبوعي")]
    Weekly = 1,

    [Display(Name = "حسب الطلب")]
    AdHoc = 2,

    /// <summary>من أول الشهر الحالي (توقيت دمشق) حتى الآن.</summary>
    [Display(Name = "شهري (من أول الشهر)")]
    Monthly = 3
}

public enum AiStudyReportStatus : byte
{
    [Display(Name = "مسودة")]
    Draft = 0,

    [Display(Name = "منشور")]
    Published = 1,

    [Display(Name = "مؤرشف")]
    Archived = 2
}

/// <summary>تقرير دراسات يومي: نشاط تشغيلي للأقسام + توصيات تدريب موظفي AI.</summary>
public sealed class CustomerServiceAiStudyReport
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    public int NetworkId { get; set; }

    public int? CreatedByAiAgentId { get; set; }

    public int? ConversationId { get; set; }

    public AiStudyReportPeriod Period { get; set; } = AiStudyReportPeriod.Daily;

    public AiStudyReportStatus Status { get; set; } = AiStudyReportStatus.Published;

    [Required]
    [StringLength(200)]
    public string Title { get; set; } = string.Empty;

    [Required]
    [StringLength(8000)]
    public string SummaryArabic { get; set; } = string.Empty;

    /// <summary>JSON ملخص لكل قسم AI (ردود، إحالات، منشورات، …).</summary>
    [Required]
    public string DepartmentsJson { get; set; } = "[]";

    /// <summary>JSON لنشاط الموظفين البشريين من سجل التدقيق داخل النظام.</summary>
    [Required]
    public string HumanActivityJson { get; set; } = "[]";

    /// <summary>JSON توصيات تدريب لموظفي AI.</summary>
    [Required]
    public string TrainingHintsJson { get; set; } = "[]";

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
