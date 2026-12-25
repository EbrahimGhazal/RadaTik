namespace RadaTik.Services.Clients;

public interface IClientLiveConnectionStore
{
    void SetServerResult(int serverId, IReadOnlyList<string> names, bool succeeded, bool trustEmptySuccess = false);

    bool TryGetServerSnapshot(int serverId, out ServerPppSessionsSnapshot? snapshot);

    /// <summary>true إذا تجاوز السيرفر عتبة الفشل المتتالي ويُتخطى مؤقتاً.</summary>
    bool IsCircuitOpen(int serverId, DateTimeOffset? now = null);

    IReadOnlyDictionary<int, IReadOnlyCollection<string>> GetUsableSessionNames(IEnumerable<int> serverIds);

    void SetCompanySnapshot(CompanyLiveConnectionSnapshot snapshot);

    bool TryGetCompanySnapshot(int companyScopeId, out CompanyLiveConnectionSnapshot? snapshot);

    Task<bool> TryEnterPollAsync(TimeSpan wait, CancellationToken ct = default);

    void ExitPoll();
}
