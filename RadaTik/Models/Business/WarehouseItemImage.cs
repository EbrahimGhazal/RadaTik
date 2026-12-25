using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using RadaTik.Models;

namespace RadaTik.Models.Business;

/// <summary>صورة مرفقة ببطاقة المادة في المستودع.</summary>
public class WarehouseItemImage
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    [Required]
    public int CompanyNetworkId { get; set; }

    [Required]
    public int WarehouseItemId { get; set; }

    [Required]
    [MaxLength(260)]
    public string PublicPath { get; set; } = string.Empty;

    [MaxLength(180)]
    public string? OriginalFileName { get; set; }

    public int SortOrder { get; set; }

    [MaxLength(450)]
    public string? CreatedByUserId { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public virtual Network? CompanyNetwork { get; set; }
    public virtual WarehouseItem? WarehouseItem { get; set; }
    public virtual ApplicationUser? CreatedByUser { get; set; }
}
