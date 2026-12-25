namespace RadaTik.Services.Clients;

public sealed record ServerPppSessionsSnapshot(
    int ServerId,
    IReadOnlyList<string> Names,
    DateTimeOffset CapturedAt,
    bool Succeeded,
    DateTimeOffset? LastFailureAt);

public sealed record CompanyLiveConnectionSnapshot(
    int CompanyScopeId,
    HashSet<int> ConnectedClientIds,
    DateTimeOffset CapturedAt,
    bool Ready,
    /// <summary>معرّف المشترك → سيرفرات ظهرت عليها جلسته النشطة فعلياً.</summary>
    IReadOnlyDictionary<int, IReadOnlyList<int>>? ConnectedClientServers = null);

public sealed class ClientLiveConnectionStatus
{
    public bool Ready { get; init; }
    public HashSet<int> ConnectedClientIds { get; init; } = [];
    public DateTimeOffset? CapturedAt { get; init; }
    /// <summary>معرّف المشترك → سيرفرات الجلسة الحية (من /ppp/active).</summary>
    public IReadOnlyDictionary<int, IReadOnlyList<int>> ConnectedClientServers { get; init; } =
        new Dictionary<int, IReadOnlyList<int>>();
}

/// <summary>حالة اتصال مشترك واحد مع أسماء السيرفرات التي ظهر عليها.</summary>
public sealed class ClientLiveSessionInfo
{
    public bool Ready { get; init; }
    public bool IsConnected { get; init; }
    public IReadOnlyList<int> ConnectedServerIds { get; init; } = [];
    public IReadOnlyList<string> ConnectedServerNames { get; init; } = [];
    public DateTimeOffset? CapturedAt { get; init; }

    public string ConnectedServersDisplay =>
        ConnectedServerNames.Count == 0
            ? string.Empty
            : string.Join(" · ", ConnectedServerNames);
}
