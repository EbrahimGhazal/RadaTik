using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using RadaTik.Models;

namespace RadaTik.Models.Business;

public class CompanySettingsChangeRequest
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    [Required]
    public int CompanyNetworkId { get; set; }

    [Required]
    [MaxLength(450)]
    public string RequestedByUserId { get; set; } = string.Empty;

    public CompanySettingsChangeStatus Status { get; set; } = CompanySettingsChangeStatus.Pending;

    /// <summary>true = طلب تهيئة أولية قبل SetupCompleted.</summary>
    public bool IsInitialSetup { get; set; }

    [Required]
    public string PayloadJson { get; set; } = "{}";

    [MaxLength(500)]
    public string? Summary { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime? ResolvedAtUtc { get; set; }

    public virtual Network? CompanyNetwork { get; set; }
    public virtual ApplicationUser? RequestedByUser { get; set; }
    public virtual ICollection<CompanySettingsChangeApproval> Approvals { get; set; } = new List<CompanySettingsChangeApproval>();
}

public class CompanySettingsChangeApproval
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    [Required]
    public int ChangeRequestId { get; set; }

    [Required]
    public int CompanyNetworkId { get; set; }

    [Required]
    [MaxLength(450)]
    public string PartnerUserId { get; set; } = string.Empty;

    public CompanySettingsApprovalDecision Decision { get; set; } = CompanySettingsApprovalDecision.Pending;

    public DateTime? DecidedAtUtc { get; set; }

    [MaxLength(500)]
    public string? Note { get; set; }

    public virtual CompanySettingsChangeRequest? ChangeRequest { get; set; }
    public virtual Network? CompanyNetwork { get; set; }
    public virtual ApplicationUser? PartnerUser { get; set; }
}
