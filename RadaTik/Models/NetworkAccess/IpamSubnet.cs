using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace RadaTik.Models.NetworkAccess;

public sealed class IpamSubnet
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    public int NetworkId { get; set; }

    [Required]
    [StringLength(80)]
    public string Name { get; set; } = string.Empty;

    [Required]
    [StringLength(32)]
    public string Cidr { get; set; } = string.Empty;

    [StringLength(45)]
    public string? Gateway { get; set; }

    public int? Vlan { get; set; }

    [StringLength(400)]
    public string? Notes { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public ICollection<IpamAllocation> Allocations { get; set; } = new List<IpamAllocation>();
}
