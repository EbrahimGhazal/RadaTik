using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace RadaTik.Models.Regulatory;

/// <summary>منح مورد محدد عند Scope = Selected.</summary>
public class RegulatoryResourceGrant
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    [Required]
    public int PolicyId { get; set; }

    [ForeignKey(nameof(PolicyId))]
    public virtual RegulatoryDisclosurePolicy? Policy { get; set; }

    public RegulatoryResourceType ResourceType { get; set; }

    /// <summary>معرّف المورد (SectorId / ServerId / ClientId / أو ApplicationUser.Id كـ hash غير مناسب — للموظفين نخزّن فهرساً رقمياً عبر جدول منفصل؟)
    /// للموظفين: نستخدم hash ثابت من UserId عبر جدول منح نصي؟ أبسط: ResourceKey نصي.</summary>
    [Required]
    [StringLength(64)]
    public string ResourceKey { get; set; } = string.Empty;
}
