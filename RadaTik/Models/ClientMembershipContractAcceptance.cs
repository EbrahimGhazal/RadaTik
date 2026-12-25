using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace RadaTik.Models;

/// <summary>
/// موافقة/توقيع إلكتروني لعقد انضمام المشترك إلى الشركة.
/// </summary>
public class ClientMembershipContractAcceptance
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public long Id { get; set; }

    [Required]
    public int ClientId { get; set; }

    [ForeignKey(nameof(ClientId))]
    public virtual Client? Client { get; set; }

    [Required]
    public int NetworkId { get; set; }

    [ForeignKey(nameof(NetworkId))]
    public virtual Network? Network { get; set; }

    [Required]
    [StringLength(200)]
    public string ContractTitle { get; set; } = string.Empty;

    /// <summary>نسخة نص العقد كما ظهرت للمشترك عند التوقيع (HTML).</summary>
    [Required]
    public string ContractBodyHtmlSnapshot { get; set; } = string.Empty;

    [Required]
    [StringLength(64)]
    public string TemplateBodyHash { get; set; } = string.Empty;

    [Required]
    [StringLength(200)]
    public string SignerFullName { get; set; } = string.Empty;

    /// <summary>توقيع الرسم كـ data:image/png;base64,...</summary>
    [Required]
    public string SignatureDataUrl { get; set; } = string.Empty;

    [Required]
    public DateTime AcceptedAtUtc { get; set; } = DateTime.UtcNow;

    [StringLength(64)]
    public string? AcceptedIp { get; set; }

    [StringLength(512)]
    public string? UserAgent { get; set; }

    [StringLength(450)]
    public string? AcceptedByUserId { get; set; }
}
