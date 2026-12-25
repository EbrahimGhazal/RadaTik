namespace RadaTik.Services.Traffic;

/// <summary>Live poll, sampling, circuit-breaker, and retention settings under <c>Traffic</c>.</summary>
public sealed class TrafficMonitoringOptions
{
    public const string SectionName = "Traffic";

    public int PollIntervalMilliseconds { get; set; } = 1500;

    public int FocusedPollIntervalMilliseconds { get; set; } = 750;

    public int BroadcastMaxParallel { get; set; } = 6;

    public int StatsSampleIntervalMinutes { get; set; } = 1;

    public int InterfaceStatsSampleIntervalMinutes { get; set; } = 5;

    public int StatsRetentionDays { get; set; } = 120;

    /// <summary>How often to purge expired samples (independent of the sample cycle).</summary>
    public int RetentionPurgeIntervalMinutes { get; set; } = 60;

    public int SamplerMaxParallel { get; set; } = 6;

    public int ConnectSendTimeoutMs { get; set; } = 8_000;

    public int ConnectReceiveTimeoutMs { get; set; } = 8_000;

    public int ConnectRetries { get; set; } = 1;

    /// <summary>Consecutive failures before opening the circuit for a server.</summary>
    public int CircuitFailureThreshold { get; set; } = 3;

    /// <summary>How long a server stays skipped after the circuit opens.</summary>
    public int CircuitOpenSeconds { get; set; } = 60;

    /// <summary>When true, JoinTraffic prefers the suggested uplink instead of all interfaces.</summary>
    public bool DefaultFocusSuggestedUplink { get; set; } = true;

    /// <summary>UI hint: treat live data older than this as stale.</summary>
    public int StaleSnapshotSeconds { get; set; } = 8;

    /// <summary>Max interface history rows persisted per server each sample cycle.</summary>
    public int InterfaceSampleMaxPerServer { get; set; } = 8;

    /// <summary>
    /// Interface/server samples older than this are downsampled to hourly averages
    /// before the full retention cutoff deletes them.
    /// </summary>
    public int DownsampleAfterDays { get; set; } = 7;
}
