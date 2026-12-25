using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace RadaTik.Models;

/// <summary>Durable interface catalog row so pickers warm without hitting MikroTik after restart.</summary>
public class MikroTikInterfaceCatalogEntry
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public long Id { get; set; }

    [Required]
    public int MikroTikServerId { get; set; }

    [ForeignKey(nameof(MikroTikServerId))]
    public virtual MikroTikServer? MikroTikServer { get; set; }

    [Required]
    public int NetworkId { get; set; }

    [Required]
    [MaxLength(128)]
    public string InterfaceName { get; set; } = "";

    [MaxLength(64)]
    public string Type { get; set; } = "";

    public bool Running { get; set; }

    public bool IsBridge { get; set; }

    [MaxLength(128)]
    public string? MemberOfBridge { get; set; }

    /// <summary>
    /// Opt-in: when true, this interface is evaluated independently for traffic alerts.
    /// </summary>
    public bool TrafficAlertEnabled { get; set; }

    /// <summary>Warn threshold for interface RX in Mbps. Null = inherit server/platform default.</summary>
    [Range(0.1, 100000)]
    public double? TrafficAlertRxWarnMbps { get; set; }

    /// <summary>Warn threshold for interface TX in Mbps. Null = inherit server/platform default.</summary>
    [Range(0.1, 100000)]
    public double? TrafficAlertTxWarnMbps { get; set; }

    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    [NotMapped]
    public bool HasTrafficAlertCustomization =>
        TrafficAlertEnabled
        || TrafficAlertRxWarnMbps.HasValue
        || TrafficAlertTxWarnMbps.HasValue;
}
