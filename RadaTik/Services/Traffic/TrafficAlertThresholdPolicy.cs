using Microsoft.Extensions.Options;
using RadaTik.Models;

namespace RadaTik.Services.Traffic;

/// <summary>
/// Resolves effective alert thresholds: interface override → server override → platform defaults.
/// </summary>
public sealed class TrafficAlertThresholdPolicy
{
    private readonly IOptionsMonitor<TrafficAlertOptions> _options;

    public TrafficAlertThresholdPolicy(IOptionsMonitor<TrafficAlertOptions> options)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    /// <summary>Platform defaults in Mbps (for UI placeholders).</summary>
    public (double RxMbps, double TxMbps) PlatformDefaultsMbps
    {
        get
        {
            (double rx, double tx) = ReadDefaultsMbps();
            return (rx, tx);
        }
    }

    public bool TryResolveServer(MikroTikServer server, out TrafficAlertThresholds thresholds)
    {
        ArgumentNullException.ThrowIfNull(server);
        if (!server.TrafficAlertEnabled)
        {
            thresholds = TrafficAlertThresholds.Disabled;
            return false;
        }

        (double defaultRx, double defaultTx) = ReadDefaultsMbps();
        thresholds = Build(
            server.TrafficAlertRxWarnMbps,
            server.TrafficAlertTxWarnMbps,
            inheritRxMbps: null,
            inheritTxMbps: null,
            defaultRx,
            defaultTx);
        return thresholds.IsActive;
    }

    public bool TryResolveInterface(
        MikroTikInterfaceCatalogEntry entry,
        MikroTikServer server,
        out TrafficAlertThresholds thresholds)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(server);

        if (!entry.TrafficAlertEnabled)
        {
            thresholds = TrafficAlertThresholds.Disabled;
            return false;
        }

        (double defaultRx, double defaultTx) = ReadDefaultsMbps();
        thresholds = Build(
            entry.TrafficAlertRxWarnMbps,
            entry.TrafficAlertTxWarnMbps,
            inheritRxMbps: server.TrafficAlertRxWarnMbps,
            inheritTxMbps: server.TrafficAlertTxWarnMbps,
            defaultRx,
            defaultTx);
        return thresholds.IsActive;
    }

    private (double RxMbps, double TxMbps) ReadDefaultsMbps()
    {
        TrafficKpiThresholdOptions kpi = _options.CurrentValue.KpiThresholds ?? new TrafficKpiThresholdOptions();
        return (
            SanitizeMbps(kpi.PeakRxWarnMbps, 150d),
            SanitizeMbps(kpi.PeakTxWarnMbps, 100d));
    }

    private static TrafficAlertThresholds Build(
        double? rxMbps,
        double? txMbps,
        double? inheritRxMbps,
        double? inheritTxMbps,
        double defaultRxMbps,
        double defaultTxMbps)
    {
        double rx = SanitizeMbps(rxMbps ?? inheritRxMbps ?? defaultRxMbps, defaultRxMbps);
        double tx = SanitizeMbps(txMbps ?? inheritTxMbps ?? defaultTxMbps, defaultTxMbps);
        return new TrafficAlertThresholds(rx * 1_000_000d, tx * 1_000_000d);
    }

    private static double SanitizeMbps(double value, double fallback)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0d)
        {
            return fallback;
        }

        return Math.Clamp(value, 0.1d, 100_000d);
    }
}
