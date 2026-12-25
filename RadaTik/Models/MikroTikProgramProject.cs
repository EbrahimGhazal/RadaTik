using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using RadaTik.Domain.MikroTikProgramming;

namespace RadaTik.Models;

/// <summary>مشروع توليد سكربت RouterOS — النص يُنفَّذ يدوياً داخل MikroTik فقط.</summary>
public sealed class MikroTikProgramProject
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    public int NetworkId { get; set; }

    [Required]
    [StringLength(200)]
    public string Title { get; set; } = string.Empty;

    [Required]
    [StringLength(40)]
    public string ScenarioKey { get; set; } = MikroTikScenarioKeys.PppoeServer;

    public MikroTikProgramTargetMode TargetMode { get; set; } = MikroTikProgramTargetMode.Fresh;

    public MikroTikProgramWorkMode WorkMode { get; set; } = MikroTikProgramWorkMode.FullBuild;

    [Required]
    [StringLength(120)]
    public string BoardModel { get; set; } = string.Empty;

    public byte RouterOsMajor { get; set; } = 7;

    [Required]
    public string IntentJson { get; set; } = "{}";

    [Required]
    public string ScriptBody { get; set; } = string.Empty;

    [Required]
    public string Instructions { get; set; } = string.Empty;

    public string? Warnings { get; set; }

    [Required]
    public string RiskFlagsJson { get; set; } = "[]";

    public MikroTikProgramStatus Status { get; set; } = MikroTikProgramStatus.Draft;

    [StringLength(450)]
    public string? CreatedByUserId { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    [ForeignKey(nameof(NetworkId))]
    [ValidateNever]
    public Network? Network { get; set; }
}
