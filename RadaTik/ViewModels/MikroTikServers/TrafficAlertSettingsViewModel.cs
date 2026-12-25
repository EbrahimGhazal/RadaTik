using System.ComponentModel.DataAnnotations;

namespace RadaTik.ViewModels.MikroTikServers;

public sealed class TrafficAlertServerListItemViewModel
{
    public int ServerId { get; set; }

    public string ServerName { get; set; } = string.Empty;

    public string Host { get; set; } = string.Empty;

    public bool IsActive { get; set; }

    public bool ServerAlertEnabled { get; set; }

    public double? ServerRxWarnMbps { get; set; }

    public double? ServerTxWarnMbps { get; set; }

    public int EnabledInterfaceAlerts { get; set; }

    public int InterfaceCount { get; set; }
}

public sealed class TrafficAlertSettingsViewModel
{
    public int ServerId { get; set; }

    public string ServerName { get; set; } = string.Empty;

    public string Host { get; set; } = string.Empty;

    public double DefaultRxWarnMbps { get; set; }

    public double DefaultTxWarnMbps { get; set; }

    [Display(Name = "تفعيل تنبيه إجمالي السيرفر")]
    public bool ServerAlertEnabled { get; set; } = true;

    [Display(Name = "عتبة RX للسيرفر (Mbps)")]
    [Range(0.1, 100000, ErrorMessage = "عتبة RX يجب أن تكون بين 0.1 و 100000")]
    public double? ServerRxWarnMbps { get; set; }

    [Display(Name = "عتبة TX للسيرفر (Mbps)")]
    [Range(0.1, 100000, ErrorMessage = "عتبة TX يجب أن تكون بين 0.1 و 100000")]
    public double? ServerTxWarnMbps { get; set; }

    public List<InterfaceTrafficAlertRowViewModel> Interfaces { get; set; } = new();
}

public sealed class InterfaceTrafficAlertRowViewModel
{
    public long CatalogEntryId { get; set; }

    public string InterfaceName { get; set; } = string.Empty;

    public string Type { get; set; } = string.Empty;

    public bool Running { get; set; }

    [Display(Name = "تفعيل")]
    public bool AlertEnabled { get; set; }

    [Display(Name = "RX (Mbps)")]
    [Range(0.1, 100000, ErrorMessage = "عتبة RX غير صالحة")]
    public double? RxWarnMbps { get; set; }

    [Display(Name = "TX (Mbps)")]
    [Range(0.1, 100000, ErrorMessage = "عتبة TX غير صالحة")]
    public double? TxWarnMbps { get; set; }
}
