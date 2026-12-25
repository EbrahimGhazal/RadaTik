namespace RadaTik.Services.Clients;

public interface IClientLiveConnectionRefreshService
{
    Task RefreshAllActiveServersAsync(CancellationToken ct = default);

    Task RefreshCompanyAsync(
        int networkId,
        bool force,
        TimeSpan waitBudget,
        CancellationToken ct = default);

    /// <summary>
    /// استعلام مباشر عن جلسات سيرفر واحد ثم إعادة بناء لقطة الشركة من النتيجة.
    /// </summary>
    Task<ServerLiveRefreshResult> RefreshServerAsync(int networkId, int serverId, CancellationToken ct = default);
}

public enum ServerLiveRefreshStatus
{
    NotFound = 0,
    Busy = 1,
    Unreachable = 2,
    Updated = 3
}

public readonly record struct ServerLiveRefreshResult(ServerLiveRefreshStatus Status);
