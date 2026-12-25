namespace RadaTik.Services.Dashboard;

public sealed class DashboardLiveConnectionInsights
{
    public bool Ready { get; init; }

    public DateTimeOffset? CapturedAt { get; init; }

    public int TotalClients { get; init; }

    public int ConnectedClients { get; init; }

    public int DisconnectedClients { get; init; }

    /// <summary>مشتركون معطّلون (انتهى اشتراكهم ولم يُجدَّد / IsActive=false).</summary>
    public int InactiveClients { get; init; }

    /// <summary>نشط وغير متصل الآن وآخر ظهور أقدم من يوم.</summary>
    public int OfflineOver1Day { get; init; }

    /// <summary>نشط وغير متصل الآن وآخر ظهور أقدم من يومين.</summary>
    public int OfflineOver2Days { get; init; }

    /// <summary>نشط وغير متصل الآن وآخر ظهور أقدم من 3 أيام.</summary>
    public int OfflineOver3Days { get; init; }

    /// <summary>نشط وغير متصل ولم يُرصد LastSeenOnline بعد (لا يدخل عدّادات المدة).</summary>
    public int OfflineUnknownDuration { get; init; }

    public IReadOnlyList<DashboardServerLiveConnectionInsight> Servers { get; init; } = [];
}

public sealed class DashboardServerLiveConnectionInsight
{
    public int ServerId { get; init; }

    public string ServerName { get; init; } = string.Empty;

    public int TotalClients { get; init; }

    public int ConnectedClients { get; init; }

    public int DisconnectedClients { get; init; }

    public int InactiveClients { get; init; }

    /// <summary>آخر استعلام /ppp/active نجح لهذا السيرفر.</summary>
    public bool Reachable { get; init; }

    public DateTimeOffset? CapturedAt { get; init; }
}

public interface IDashboardLiveConnectionInsightsService
{
    Task<DashboardLiveConnectionInsights> GetAsync(int networkId, CancellationToken ct = default);
}
