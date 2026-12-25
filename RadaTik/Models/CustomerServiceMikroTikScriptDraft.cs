using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace RadaTik.Models;

public enum MikroTikScriptDraftStatus : byte
{
    [Display(Name = "مسودة")]
    Draft = 0,

    [Display(Name = "قيد المراجعة")]
    UnderReview = 1,

    [Display(Name = "يحتاج تعديلات")]
    NeedsChanges = 2,

    [Display(Name = "جاهز للنسخ")]
    Ready = 3,

    [Display(Name = "مرفوض")]
    Discarded = 4
}

/// <summary>مسودة سكربت RouterOS للنسخ اليدوي في Winbox — بلا تنفيذ تلقائي.</summary>
public sealed class CustomerServiceMikroTikScriptDraft
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    public int NetworkId { get; set; }

    public int? ConversationId { get; set; }

    public int? CreatedByAiAgentId { get; set; }

    public int? ReviewedByAiAgentId { get; set; }

    [Required]
    [StringLength(120)]
    public string BoardModel { get; set; } = string.Empty;

    /// <summary>إصدار RouterOS الرئيسي: 6 أو 7.</summary>
    public byte RouterOsMajor { get; set; } = 7;

    [Required]
    [StringLength(200)]
    public string RequestTitle { get; set; } = string.Empty;

    [Required]
    public string RequestDetail { get; set; } = string.Empty;

    public string? Assumptions { get; set; }

    [Required]
    public string ScriptBody { get; set; } = string.Empty;

    public string? Warnings { get; set; }

    [Required]
    public string RiskFlagsJson { get; set; } = "[]";

    public string? ReviewNotes { get; set; }

    public MikroTikScriptDraftStatus Status { get; set; } = MikroTikScriptDraftStatus.Draft;

    public DateTime? ManagerAcknowledgedAtUtc { get; set; }

    [StringLength(450)]
    public string? AcknowledgedByUserId { get; set; }

    public DateTime? CopiedAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime? ReviewedAtUtc { get; set; }

    [ForeignKey(nameof(NetworkId))]
    [ValidateNever]
    public Network? Network { get; set; }

    [ForeignKey(nameof(CreatedByAiAgentId))]
    [ValidateNever]
    public NetworkCustomerServiceAiAgent? CreatedByAiAgent { get; set; }

    [ForeignKey(nameof(ReviewedByAiAgentId))]
    [ValidateNever]
    public NetworkCustomerServiceAiAgent? ReviewedByAiAgent { get; set; }
}
