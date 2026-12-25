using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace RadaTik.Models;

public class MikroTikInterfaceTrafficSample
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public long Id { get; set; }

    [Required]
    public int NetworkId { get; set; }

    [ForeignKey(nameof(NetworkId))]
    public virtual Network? Network { get; set; }

    [Required]
    public int MikroTikServerId { get; set; }

    [ForeignKey(nameof(MikroTikServerId))]
    public virtual MikroTikServer? MikroTikServer { get; set; }

    [Required]
    [MaxLength(128)]
    public string InterfaceName { get; set; } = "";

    [Required]
    public DateTime CapturedAtUtc { get; set; } = DateTime.UtcNow;

    public double RxBps { get; set; }

    public double TxBps { get; set; }
}
