namespace RadaTik.Services.Traffic;

/// <summary>
/// Per-server circuit breaker so unreachable MikroTik hosts do not starve live poll / sampling.
/// </summary>
public interface ITrafficServerCircuitBreaker
{
    /// <summary>True while the server should be skipped (open or cooling down).</summary>
    bool IsOpen(int serverId);

    void RecordSuccess(int serverId);

    void RecordFailure(int serverId);

    /// <summary>Friendly Arabic reason when open; otherwise null.</summary>
    string? GetClientMessage(int serverId);
}
