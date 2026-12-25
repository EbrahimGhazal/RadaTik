namespace RadaTik.Services.Traffic;

/// <summary>Resolved warn thresholds used by the alert scanner (bits per second).</summary>
public readonly record struct TrafficAlertThresholds(double RxWarnBps, double TxWarnBps)
{
    public static TrafficAlertThresholds Disabled { get; } = new(0d, 0d);

    public bool IsActive => RxWarnBps > 0d || TxWarnBps > 0d;
}

public enum TrafficAlertScope
{
    Server = 0,
    Interface = 1,
}

public sealed record TrafficAlertBreach(
    TrafficAlertScope Scope,
    int ServerId,
    string ServerName,
    int NetworkId,
    string? InterfaceName,
    bool RxExceeded,
    bool TxExceeded,
    double AvgRxBps,
    double AvgTxBps,
    double RxWarnBps,
    double TxWarnBps,
    TimeSpan SustainWindow);
