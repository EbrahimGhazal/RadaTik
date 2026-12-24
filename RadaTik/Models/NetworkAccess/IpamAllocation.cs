using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace RadaTik.Models.NetworkAccess;

public sealed class IpamAllocation
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    public int NetworkId { get; set; }

    public int SubnetId { get; set; }

    [ForeignKey(nameof(SubnetId))]
    public IpamSubnet? Subnet { get; set; }

    [Required]
    [StringLength(45)]
    public string Address { get; set; } = string.Empty;

    public int? ClientId { get; set; }

    [ForeignKey(nameof(ClientId))]
    public Client? Client { get; set; }

    [Required]
    [StringLength(120)]
    public string Label { get; set; } = string.Empty;

    [StringLength(400)]
    public string? Notes { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
