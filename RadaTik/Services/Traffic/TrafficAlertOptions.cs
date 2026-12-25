namespace RadaTik.Services.Traffic;

/// <summary>Bound from the <c>Traffic</c> configuration section.</summary>
public sealed class TrafficAlertOptions
{
    public const string SectionName = "Traffic";

    public int AlertCheckIntervalMinutes { get; set; } = 2;

    public int AlertSustainMinutes { get; set; } = 5;

    public int InterfaceStatsSampleIntervalMinutes { get; set; } = 5;

    public TrafficKpiThresholdOptions KpiThresholds { get; set; } = new();
}

public sealed class TrafficKpiThresholdOptions
{
    public double PeakRxWarnMbps { get; set; } = 150d;

    public double PeakTxWarnMbps { get; set; } = 100d;
}
