using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace RadaTik.Models.NetworkAccess;

public sealed class RadiusEndpoint
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    public int NetworkId { get; set; }

    [Required]
    [StringLength(80)]
    public string Name { get; set; } = string.Empty;

    [Required]
    [StringLength(200)]
    public string Host { get; set; } = string.Empty;

    public int AuthPort { get; set; } = 1812;

    public int AccountingPort { get; set; } = 1813;

    [StringLength(800)]
    public string? SecretProtected { get; set; }

    [StringLength(400)]
    public string? Notes { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
