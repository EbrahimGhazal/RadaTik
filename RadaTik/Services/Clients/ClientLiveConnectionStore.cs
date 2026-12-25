using System.Collections.Concurrent;

namespace RadaTik.Services.Clients;

public sealed class ClientLiveConnectionStore : IClientLiveConnectionStore, IDisposable
{
    public static readonly TimeSpan CircuitOpenDuration = TimeSpan.FromMinutes(3);
    public const int CircuitFailureThreshold = 3;

    private readonly ConcurrentDictionary<int, ServerPppSessionsSnapshot> _servers = new();
    private readonly ConcurrentDictionary<int, CompanyLiveConnectionSnapshot> _companies = new();
    private readonly ConcurrentDictionary<int, int> _consecutiveFailures = new();
    private readonly ConcurrentDictionary<int, DateTimeOffset> _circuitOpenUntil = new();
    private readonly SemaphoreSlim _pollLock = new(1, 1);

    public void SetServerResult(int serverId, IReadOnlyList<string> names, bool succeeded, bool trustEmptySuccess = false)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        if (succeeded)
        {
            _consecutiveFailures[serverId] = 0;
            _circuitOpenUntil.TryRemove(serverId, out _);

            // نجاح بقائمة فارغة بعد لقطة فيها جلسات غالباً قراءة ناقصة — لا تمسح المتصلين.
            // التحديث اليدوي لسيرفر واحد يثق بالنتيجة حتى لو كانت فارغة.
            if (!trustEmptySuccess
                && names.Count == 0
                && _servers.TryGetValue(serverId, out ServerPppSessionsSnapshot? previousGood)
                && previousGood.Names.Count > 0)
            {
                _servers[serverId] = previousGood with
                {
                    CapturedAt = now,
                    Succeeded = true,
                    LastFailureAt = null
                };
                return;
            }

            _servers[serverId] = new ServerPppSessionsSnapshot(
                serverId,
                names,
                now,
                Succeeded: true,
                LastFailureAt: null);
            return;
        }

        int failures = _consecutiveFailures.AddOrUpdate(serverId, 1, (_, n) => n + 1);
        bool openCircuit = failures >= CircuitFailureThreshold;
        if (openCircuit)
        {
            _circuitOpenUntil[serverId] = now.Add(CircuitOpenDuration);
        }

        // فشل عابر (قبل عتبة القاطع): أبقِ آخر جلسات ناجحة حتى لا يظهر الراوتر «خارج الخدمة»
        // والمشتركون «غير متصلين» بسبب timeout مؤقت بينما PPPoE يعمل.
        if (!openCircuit
            && _servers.TryGetValue(serverId, out ServerPppSessionsSnapshot? previous)
            && previous is { Succeeded: true }
            && previous.Names.Count > 0)
        {
            _servers[serverId] = previous with { LastFailureAt = now };
            return;
        }

        // لا لقطة ناجحة سابقة، أو القاطع فُتح: امسح واعتبره غير متاح.
        _servers[serverId] = new ServerPppSessionsSnapshot(
            serverId,
            [],
            now,
            Succeeded: false,
            LastFailureAt: now);
    }

    public bool IsCircuitOpen(int serverId, DateTimeOffset? now = null)
    {
        DateTimeOffset clock = now ?? DateTimeOffset.UtcNow;
        if (!_circuitOpenUntil.TryGetValue(serverId, out DateTimeOffset until))
        {
            return false;
        }

        if (until > clock)
        {
            return true;
        }

        // انتهت التهدئة: صفّر العداد وأسقط لقطة الفشل العالقة حتى لا يبقى «خارج الخدمة»
        // ولا يُعاد فتح القاطع من أول فشل لاحق بسبب عداد قديم.
        _circuitOpenUntil.TryRemove(serverId, out _);
        _consecutiveFailures[serverId] = 0;
        if (_servers.TryGetValue(serverId, out ServerPppSessionsSnapshot? snap) && !snap.Succeeded)
        {
            _servers.TryRemove(serverId, out _);
        }

        return false;
    }

    public bool TryGetServerSnapshot(int serverId, out ServerPppSessionsSnapshot? snapshot) =>
        _servers.TryGetValue(serverId, out snapshot);

    public IReadOnlyDictionary<int, IReadOnlyCollection<string>> GetUsableSessionNames(IEnumerable<int> serverIds)
    {
        Dictionary<int, IReadOnlyCollection<string>> result = [];
        foreach (int serverId in serverIds.Distinct())
        {
            if (_servers.TryGetValue(serverId, out ServerPppSessionsSnapshot? snapshot)
                && snapshot.Succeeded)
            {
                result[serverId] = snapshot.Names.ToHashSet(StringComparer.OrdinalIgnoreCase);
            }
        }

        return result;
    }

    public void SetCompanySnapshot(CompanyLiveConnectionSnapshot snapshot)
    {
        _companies[snapshot.CompanyScopeId] = snapshot with
        {
            ConnectedClientIds = [.. snapshot.ConnectedClientIds],
            ConnectedClientServers = CloneConnectedServers(snapshot.ConnectedClientServers)
        };
    }

    public bool TryGetCompanySnapshot(int companyScopeId, out CompanyLiveConnectionSnapshot? snapshot)
    {
        if (!_companies.TryGetValue(companyScopeId, out snapshot) || snapshot == null)
        {
            snapshot = null;
            return false;
        }

        snapshot = snapshot with
        {
            ConnectedClientIds = [.. snapshot.ConnectedClientIds],
            ConnectedClientServers = CloneConnectedServers(snapshot.ConnectedClientServers)
        };
        return true;
    }

    private static IReadOnlyDictionary<int, IReadOnlyList<int>> CloneConnectedServers(
        IReadOnlyDictionary<int, IReadOnlyList<int>>? source)
    {
        if (source == null || source.Count == 0)
        {
            return new Dictionary<int, IReadOnlyList<int>>();
        }

        return source.ToDictionary(
            pair => pair.Key,
            pair => (IReadOnlyList<int>)pair.Value.ToArray());
    }

    public Task<bool> TryEnterPollAsync(TimeSpan wait, CancellationToken ct = default) =>
        _pollLock.WaitAsync(wait, ct);

    public void ExitPoll()
    {
        try
        {
            _pollLock.Release();
        }
        catch (SemaphoreFullException)
        {
            // تجاهل تحرير زائد
        }
    }

    public void Dispose() => _pollLock.Dispose();
}
