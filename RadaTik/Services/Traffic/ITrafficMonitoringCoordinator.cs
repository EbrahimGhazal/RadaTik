namespace RadaTik.Services.Traffic;

public interface ITrafficMonitoringCoordinator
{
    void RegisterClient(string connectionId, (int networkId, int serverId) networkApiKey);

    void UnregisterClient(string connectionId, (int networkId, int serverId) networkApiKey);

    void UnregisterAllForConnection(string connectionId);

    /// <summary>
    /// Update which interfaces this connection wants for a server.
    /// <paramref name="interfaceNames"/> null/empty with <paramref name="allInterfaces"/> true = full snapshot
    /// (non-PPPoE unless <paramref name="includeDynamicPppoe"/> is true).
    /// </summary>
    void SetFocus(
        string connectionId,
        (int networkId, int serverId) key,
        bool allInterfaces,
        IReadOnlyList<string>? interfaceNames,
        bool includeDynamicPppoe = false);

    IReadOnlyCollection<(int NetworkId, int ServerId)> GetActiveTargets();

    /// <summary>
    /// Merged focus for a server across all watchers.
    /// </summary>
    TrafficServerFocus GetFocusFor((int networkId, int serverId) key);
}

public sealed class TrafficServerFocus
{
    public bool AllInterfaces { get; init; }

    /// <summary>Specific interface names when <see cref="AllInterfaces"/> is false.</summary>
    public IReadOnlyList<string> InterfaceNames { get; init; } = Array.Empty<string>();

    /// <summary>
    /// When true with <see cref="AllInterfaces"/>, live snapshot includes dynamic PPPoE sessions.
    /// Prefer selecting specific PPPoE names instead on busy concentrators.
    /// </summary>
    public bool IncludeDynamicPppoe { get; init; }
}
