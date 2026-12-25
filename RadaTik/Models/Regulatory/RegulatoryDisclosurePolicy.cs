using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace RadaTik.Models.Regulatory;

/// <summary>سياسة إفصاح الشركة للهيئة الناظمة — وحدة + نطاق + حقول حساسة.</summary>
public class RegulatoryDisclosurePolicy
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    [Required]
    public int CompanyNetworkId { get; set; }

    [ForeignKey(nameof(CompanyNetworkId))]
    public virtual Network? CompanyNetwork { get; set; }

    public RegulatoryScopeMode SectorsScope { get; set; } = RegulatoryScopeMode.None;
    public RegulatoryScopeMode ServersScope { get; set; } = RegulatoryScopeMode.None;
    public RegulatoryScopeMode ClientsScope { get; set; } = RegulatoryScopeMode.None;
    public RegulatoryScopeMode EmployeesScope { get; set; } = RegulatoryScopeMode.None;

    public bool ShowClientPhone { get; set; }
    public bool ShowClientAddress { get; set; }
    public bool ShowClientSid { get; set; } = true;

    /// <summary>إظهار إحداثيات مواقع الأبراج/المرسلات للهيئة الناظمة.</summary>
    public bool ShowSectorLocations { get; set; }

    /// <summary>
    /// عند ClientsScope = ByServers: إذا true يُعرض أيضاً المشتركون الجدد على السيرفرات المحددة لاحقاً.
    /// إذا false تُثبَّت قائمة المشتركين الحالية وقت الحفظ فقط.
    /// </summary>
    public bool AutoIncludeNewClientsOnServers { get; set; }

    public bool ShowEmployeePhone { get; set; }
    public bool ShowEmployeeEmail { get; set; }

    [StringLength(450)]
    public string? UpdatedByUserId { get; set; }

    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public virtual ICollection<RegulatoryResourceGrant> Grants { get; set; } = new List<RegulatoryResourceGrant>();
}
