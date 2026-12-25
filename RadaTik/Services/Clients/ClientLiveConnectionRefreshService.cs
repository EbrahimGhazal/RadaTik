using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Services.MikroTik;
// ISubscriberActivityService lives in RadaTik.Services
using RadaTik.Services;

namespace RadaTik.Services.Clients;

public sealed class ClientLiveConnectionRefreshService(
    ApplicationDbContext db,
    IMikroTikPppoeUserService mikroTik,
    IClientLiveConnectionStore store,
    IServiceScopeFactory scopeFactory,
    ISubscriberActivityService activityService,
    ILogger<ClientLiveConnectionRefreshService> logger)
    : IClientLiveConnectionRefreshService
{
    /// <summary>انتظار قصير لمسار JSON عند عدم جاهزية الكاش (مع التحديث التدريجي يظهر Ready أبكر).</summary>
    public static readonly TimeSpan RequestWaitBudget = TimeSpan.FromSeconds(2);

    public static readonly TimeSpan ForceRefreshWaitBudget = TimeSpan.FromSeconds(12);

    /// <summary>بعد هذه المدة تُعتبر اللقطة قديمة ويُشغَّل تحديث خلفي دون حجب الصفحة.</summary>
    public static readonly TimeSpan SoftFreshnessAge = TimeSpan.FromSeconds(12);

    private readonly ApplicationDbContext _db = db;
    private readonly IMikroTikPppoeUserService _mikroTik = mikroTik;
    private readonly IClientLiveConnectionStore _store = store;
    private readonly IServiceScopeFactory _scopeFactory = scopeFactory;
    private readonly ISubscriberActivityService _activityService = activityService;
    private readonly ILogger<ClientLiveConnectionRefreshService> _logger = logger;

    public static bool IsStale(CompanyLiveConnectionSnapshot snapshot, DateTimeOffset? now = null)
    {
        DateTimeOffset clock = now ?? DateTimeOffset.UtcNow;
        return clock - snapshot.CapturedAt > SoftFreshnessAge;
    }

    public async Task RefreshAllActiveServersAsync(CancellationToken ct = default)
    {
        if (!await _store.TryEnterPollAsync(TimeSpan.Zero, ct))
        {
            return;
        }

        try
        {
            List<int> serverIds = await _db.MikroTikServers
                .AsNoTracking()
                .Where(s => s.IsActive)
                .Select(s => s.Id)
                .ToListAsync(ct);

            await PollServersAndRebuildAsync(serverIds, ensureCompanyScopeId: null, ct);
        }
        finally
        {
            _store.ExitPoll();
        }
    }

    public async Task RefreshCompanyAsync(
        int networkId,
        bool force,
        TimeSpan waitBudget,
        CancellationToken ct = default)
    {
        List<int> companyNetworkIds = await PricingChargeHelper.GetCompanyScopeNetworkIdsForSelectedAsync(
            _db,
            networkId,
            ct);
        int cacheScopeId = companyNetworkIds.Count > 0 ? companyNetworkIds[0] : networkId;

        if (!force
            && _store.TryGetCompanySnapshot(cacheScopeId, out CompanyLiveConnectionSnapshot? cached)
            && cached is { Ready: true }
            && !IsStale(cached))
        {
            return;
        }

        HashSet<int> serverIds = await LoadActiveServerIdsAsync(companyNetworkIds, ct);
        DateTimeOffset pollStartedAt = DateTimeOffset.UtcNow;
        StartDetachedPoll(serverIds, cacheScopeId);
        await WaitForCompanyReadyAsync(
            cacheScopeId,
            waitBudget,
            ct,
            newerThan: force ? pollStartedAt : null);
    }

    public async Task<ServerLiveRefreshResult> RefreshServerAsync(
        int networkId,
        int serverId,
        CancellationToken ct = default)
    {
        if (serverId <= 0)
        {
            return new ServerLiveRefreshResult(ServerLiveRefreshStatus.NotFound);
        }

        List<int> companyNetworkIds = await PricingChargeHelper.GetCompanyScopeNetworkIdsForSelectedAsync(
            _db,
            networkId,
            ct);
        if (companyNetworkIds.Count == 0)
        {
            companyNetworkIds = [networkId];
        }

        int cacheScopeId = companyNetworkIds[0];
        HashSet<int> allowed = await LoadActiveServerIdsAsync(companyNetworkIds, ct);
        if (!allowed.Contains(serverId))
        {
            return new ServerLiveRefreshResult(ServerLiveRefreshStatus.NotFound);
        }

        if (!await _store.TryEnterPollAsync(TimeSpan.FromSeconds(30), ct))
        {
            return new ServerLiveRefreshResult(ServerLiveRefreshStatus.Busy);
        }

        try
        {
            IReadOnlyList<PppActiveSessionQueryResult> results =
                await _mikroTik.QueryActivePppSessionNamesByServerAsync([serverId], ct);
            PppActiveSessionQueryResult? result = results.FirstOrDefault(r => r.ServerId == serverId);
            if (result is not { Succeeded: true })
            {
                _store.SetServerResult(serverId, [], succeeded: false);
                bool stillUsable = _store.TryGetServerSnapshot(serverId, out ServerPppSessionsSnapshot? kept)
                    && kept is { Succeeded: true };
                await RebuildCompanySnapshotAsync(cacheScopeId, anyServerSucceeded: stillUsable, ct);
                // فشل عابر مع بقاء آخر قراءة ناجحة ≠ خارج الخدمة.
                return new ServerLiveRefreshResult(
                    stillUsable && !_store.IsCircuitOpen(serverId)
                        ? ServerLiveRefreshStatus.Updated
                        : ServerLiveRefreshStatus.Unreachable);
            }

            _store.SetServerResult(serverId, result.Names, succeeded: true, trustEmptySuccess: true);
            await RebuildCompanySnapshotAsync(cacheScopeId, anyServerSucceeded: true, ct);
            return new ServerLiveRefreshResult(ServerLiveRefreshStatus.Updated);
        }
        finally
        {
            _store.ExitPoll();
        }
    }

    private void StartDetachedPoll(IReadOnlyCollection<int> serverIds, int companyScopeId)
    {
        IReadOnlyList<int> capturedIds = serverIds.ToList();
        _ = Task.Run(async () =>
        {
            try
            {
                using IServiceScope scope = _scopeFactory.CreateScope();
                ClientLiveConnectionRefreshService inner =
                    scope.ServiceProvider.GetRequiredService<ClientLiveConnectionRefreshService>();
                await inner.RunPollExclusiveAsync(capturedIds, companyScopeId, CancellationToken.None);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "فشل التحديث المنفصل لحالة الاتصال");
            }
        });
    }

    public async Task RunPollExclusiveAsync(
        IReadOnlyCollection<int> serverIds,
        int? companyScopeId,
        CancellationToken ct)
    {
        if (!await _store.TryEnterPollAsync(TimeSpan.Zero, ct))
        {
            return;
        }

        try
        {
            await PollServersAndRebuildAsync(serverIds, companyScopeId, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "فشل جمع جلسات /ppp/active من سيرفرات MikroTik");
        }
        finally
        {
            _store.ExitPoll();
        }
    }

    private async Task PollServersAndRebuildAsync(
        IReadOnlyCollection<int> serverIds,
        int? ensureCompanyScopeId,
        CancellationToken ct)
    {
        List<int> pollIds = serverIds
            .Distinct()
            .Where(id => !_store.IsCircuitOpen(id))
            .ToList();

        // إن فُتحت الدائرة لكل السيرفرات: أعد بناء اللقطة من الكاش فقط.
        if (pollIds.Count == 0)
        {
            HashSet<int> scopes = [];
            if (ensureCompanyScopeId.HasValue)
            {
                scopes.Add(ensureCompanyScopeId.Value);
            }

            foreach (int companyScopeId in scopes)
            {
                await RebuildCompanySnapshotAsync(companyScopeId, anyServerSucceeded: false, ct);
            }

            return;
        }

        if (pollIds.Count < serverIds.Distinct().Count())
        {
            _logger.LogInformation(
                "تخطي {Skipped} سيرفر(ات) بسبب قاطع الدائرة؛ سيتم الاستعلام عن {Poll}",
                serverIds.Distinct().Count() - pollIds.Count,
                pollIds.Count);
        }

        Dictionary<int, HashSet<int>> serverToCompanyScopes =
            await BuildServerToCompanyScopeMapAsync(pollIds, ensureCompanyScopeId, ct);

        HashSet<int> touchedCompanyScopes = [];
        if (ensureCompanyScopeId.HasValue)
        {
            touchedCompanyScopes.Add(ensureCompanyScopeId.Value);
        }

        foreach (HashSet<int> scopes in serverToCompanyScopes.Values)
        {
            touchedCompanyScopes.UnionWith(scopes);
        }

        ConcurrentDictionary<int, byte> companiesWithSuccessThisPoll = new();
        using SemaphoreSlim rebuildGate = new(1, 1);

        async Task ApplyServerResultAsync(PppActiveSessionQueryResult result, CancellationToken token)
        {
            _store.SetServerResult(result.ServerId, result.Names, result.Succeeded);

            HashSet<int> scopes = [];
            if (serverToCompanyScopes.TryGetValue(result.ServerId, out HashSet<int>? mapped))
            {
                scopes.UnionWith(mapped);
            }

            if (ensureCompanyScopeId.HasValue)
            {
                scopes.Add(ensureCompanyScopeId.Value);
            }

            if (result.Succeeded)
            {
                foreach (int scopeId in scopes)
                {
                    companiesWithSuccessThisPoll[scopeId] = 0;
                }
            }

            await rebuildGate.WaitAsync(token);
            try
            {
                foreach (int companyScopeId in scopes)
                {
                    bool anySucceeded = companiesWithSuccessThisPoll.ContainsKey(companyScopeId);
                    await RebuildCompanySnapshotAsync(companyScopeId, anySucceeded, token);
                    touchedCompanyScopes.Add(companyScopeId);
                }
            }
            finally
            {
                rebuildGate.Release();
            }
        }

        IReadOnlyList<PppActiveSessionQueryResult> results =
            await _mikroTik.QueryActivePppSessionNamesByServerAsync(
                pollIds,
                ct,
                ApplyServerResultAsync);

        // مزامنة نهائية من قائمة النتائج (تدعم أيضاً الـ mocks التي لا تستدعي الـ callback).
        await rebuildGate.WaitAsync(ct);
        try
        {
            foreach (PppActiveSessionQueryResult result in results)
            {
                _store.SetServerResult(result.ServerId, result.Names, result.Succeeded);
                if (!serverToCompanyScopes.TryGetValue(result.ServerId, out HashSet<int>? scopes))
                {
                    scopes = ensureCompanyScopeId.HasValue ? [ensureCompanyScopeId.Value] : [];
                }
                else if (ensureCompanyScopeId.HasValue)
                {
                    scopes = [.. scopes, ensureCompanyScopeId.Value];
                }

                touchedCompanyScopes.UnionWith(scopes);
                if (result.Succeeded)
                {
                    foreach (int scopeId in scopes)
                    {
                        companiesWithSuccessThisPoll[scopeId] = 0;
                    }
                }
            }

            if (touchedCompanyScopes.Count == 0 && ensureCompanyScopeId.HasValue)
            {
                touchedCompanyScopes.Add(ensureCompanyScopeId.Value);
            }

            foreach (int companyScopeId in touchedCompanyScopes)
            {
                bool anySucceeded = companiesWithSuccessThisPoll.ContainsKey(companyScopeId);
                await RebuildCompanySnapshotAsync(companyScopeId, anySucceeded, ct);
            }
        }
        finally
        {
            rebuildGate.Release();
        }
    }

    private async Task<Dictionary<int, HashSet<int>>> BuildServerToCompanyScopeMapAsync(
        IReadOnlyCollection<int> serverIds,
        int? ensureCompanyScopeId,
        CancellationToken ct)
    {
        Dictionary<int, HashSet<int>> map = [];
        List<int> knownServerIds = serverIds.Distinct().ToList();
        if (knownServerIds.Count == 0)
        {
            return map;
        }

        var rows = await _db.MikroTikServers
            .AsNoTracking()
            .Where(s => knownServerIds.Contains(s.Id) && s.NetworkId.HasValue)
            .Select(s => new { s.Id, NetworkId = s.NetworkId!.Value })
            .ToListAsync(ct);

        Dictionary<int, int> networkToScope = [];
        foreach (int networkId in rows.Select(r => r.NetworkId).Distinct())
        {
            List<int> scope = await PricingChargeHelper.GetCompanyScopeNetworkIdsForSelectedAsync(
                _db,
                networkId,
                ct);
            networkToScope[networkId] = scope.Count > 0 ? scope[0] : networkId;
        }

        foreach (var row in rows)
        {
            int scopeId = networkToScope[row.NetworkId];
            if (!map.TryGetValue(row.Id, out HashSet<int>? scopes))
            {
                scopes = [];
                map[row.Id] = scopes;
            }

            scopes.Add(scopeId);
            if (ensureCompanyScopeId.HasValue)
            {
                scopes.Add(ensureCompanyScopeId.Value);
            }
        }

        return map;
    }

    private async Task RebuildCompanySnapshotAsync(
        int companyScopeId,
        bool anyServerSucceeded,
        CancellationToken ct)
    {
        List<int> companyNetworkIds = await PricingChargeHelper.GetCompanyScopeNetworkIdsAsync(
            _db,
            companyScopeId);
        if (companyNetworkIds.Count == 0)
        {
            companyNetworkIds = [companyScopeId];
        }

        List<Client> clients = await _db.Clients
            .AsNoTracking()
            .Where(c =>
                c.NetworkId.HasValue
                && companyNetworkIds.Contains(c.NetworkId.Value)
                && c.UserName != null)
            .Select(c => new Client
            {
                Id = c.Id,
                UserName = c.UserName,
                MikroTikServerId = c.MikroTikServerId,
                ActiveServingServerId = c.ActiveServingServerId,
                IsActive = c.IsActive
            })
            .ToListAsync(ct);

        List<int> clientIds = clients.Select(c => c.Id).ToList();
        if (clientIds.Count > 0)
        {
            var presenceRows = await _db.ClientServerPresences
                .AsNoTracking()
                .Where(p => clientIds.Contains(p.ClientId))
                .Select(p => new { p.ClientId, p.MikroTikServerId })
                .ToListAsync(ct);
            Dictionary<int, List<ClientServerPresence>> byClient = presenceRows
                .GroupBy(p => p.ClientId)
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(p => new ClientServerPresence
                    {
                        ClientId = p.ClientId,
                        MikroTikServerId = p.MikroTikServerId
                    }).ToList());
            foreach (Client client in clients)
            {
                if (byClient.TryGetValue(client.Id, out List<ClientServerPresence>? rowsForClient))
                {
                    client.ServerPresences = rowsForClient;
                }
            }
        }

        HashSet<int> serverIds = await LoadActiveServerIdsAsync(companyNetworkIds, ct);
        IReadOnlyDictionary<int, IReadOnlyCollection<string>> namesByServer =
            _store.GetUsableSessionNames(serverIds);
        int usableSessionCount = namesByServer.Values.Sum(names => names.Count);

        // كل الراوترات فشلت ولا جلسات ناجحة حالية: اعتبر الجميع غير متصل (لا تُبقِ كاش قديم).
        if (!anyServerSucceeded && usableSessionCount == 0)
        {
            bool hadPriorReady = _store.TryGetCompanySnapshot(companyScopeId, out CompanyLiveConnectionSnapshot? previous)
                && previous is { Ready: true };

            _store.SetCompanySnapshot(new CompanyLiveConnectionSnapshot(
                companyScopeId,
                [],
                DateTimeOffset.UtcNow,
                // إن سبق ونجح الاستعلام: Ready=true مع صفر متصلين (السيرفرات خارج الخدمة).
                // وإلا Ready=false حتى لا نعرض «غير متصل» قبل أول نتيجة موثوقة.
                Ready: hadPriorReady,
                ConnectedClientServers: new Dictionary<int, IReadOnlyList<int>>()));
            return;
        }

        Dictionary<int, IReadOnlyCollection<string>> normalized = namesByServer.ToDictionary(
            pair => pair.Key,
            pair => (IReadOnlyCollection<string>)pair.Value
                .Select(ClientLiveConnectionMatcher.NormalizeUserName)
                .Where(name => name.Length > 0)
                .ToHashSet(StringComparer.OrdinalIgnoreCase));

        Dictionary<int, HashSet<int>> connectedByClient =
            ClientLiveConnectionMatcher.MatchClientServers(clients, normalized);
        HashSet<int> connectedIds = connectedByClient.Keys.ToHashSet();
        Dictionary<int, IReadOnlyList<int>> connectedServers = connectedByClient.ToDictionary(
            pair => pair.Key,
            pair => (IReadOnlyList<int>)pair.Value.OrderBy(id => id).ToArray());

        _store.SetCompanySnapshot(new CompanyLiveConnectionSnapshot(
            companyScopeId,
            connectedIds,
            DateTimeOffset.UtcNow,
            Ready: true,
            ConnectedClientServers: connectedServers));

        await PersistLastSeenOnlineAsync(connectedByClient, ct);
        await PersistInternetActivityAsync(clientIds, connectedByClient, ct);
    }

    private async Task PersistInternetActivityAsync(
        IReadOnlyCollection<int> companyClientIds,
        IReadOnlyDictionary<int, HashSet<int>> connectedByClient,
        CancellationToken ct)
    {
        try
        {
            await _activityService.SyncInternetPresenceAsync(companyClientIds, connectedByClient, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "تعذر مزامنة جلسات حضور الإنترنت لـ {Count} مشتركاً", companyClientIds.Count);
        }
    }

    /// <summary>
    /// يحدّث LastSeenOnlineUtc للمشتركين الظاهرين في /ppp/active (مع تخفيف الكتابة كل بضع دقائق).
    /// لا يُستدعى عند فشل كل الراوترات حتى لا نعتبر الجميع «رُصدوا» بالخطأ.
    /// </summary>
    private async Task PersistLastSeenOnlineAsync(
        IReadOnlyDictionary<int, HashSet<int>> connectedByClient,
        CancellationToken ct)
    {
        if (connectedByClient.Count == 0)
        {
            return;
        }

        DateTime nowUtc = DateTime.UtcNow;
        DateTime staleBefore = nowUtc - ClientOfflineDuration.PersistMinInterval;
        List<int> connectedIds = connectedByClient.Keys.ToList();

        List<Client> toTouch = await _db.Clients
            .Where(c =>
                connectedIds.Contains(c.Id)
                && (c.LastSeenOnlineUtc == null || c.LastSeenOnlineUtc < staleBefore))
            .ToListAsync(ct);

        if (toTouch.Count == 0)
        {
            return;
        }

        foreach (Client client in toTouch)
        {
            client.LastSeenOnlineUtc = nowUtc;
        }

        List<(int ClientId, int ServerId)> presenceKeys = [];
        foreach (Client client in toTouch)
        {
            if (!connectedByClient.TryGetValue(client.Id, out HashSet<int>? serverIds))
            {
                continue;
            }

            foreach (int serverId in serverIds)
            {
                presenceKeys.Add((client.Id, serverId));
            }
        }

        if (presenceKeys.Count > 0)
        {
            List<int> presenceClientIds = presenceKeys.Select(k => k.ClientId).Distinct().ToList();
            List<ClientServerPresence> presenceRows = await _db.ClientServerPresences
                .Where(p => presenceClientIds.Contains(p.ClientId))
                .ToListAsync(ct);

            HashSet<(int ClientId, int ServerId)> keySet = presenceKeys.ToHashSet();
            foreach (ClientServerPresence row in presenceRows)
            {
                if (keySet.Contains((row.ClientId, row.MikroTikServerId))
                    && ClientOfflineDuration.NeedsPersist(row.LastSeenActiveUtc, nowUtc))
                {
                    row.LastSeenActiveUtc = nowUtc;
                }
            }
        }

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "تعذر حفظ LastSeenOnlineUtc لـ {Count} مشتركاً", toTouch.Count);
        }
    }

    private async Task<HashSet<int>> LoadActiveServerIdsAsync(
        IReadOnlyCollection<int> companyNetworkIds,
        CancellationToken ct)
    {
        HashSet<int> serverIds = await _db.MikroTikServers
            .AsNoTracking()
            .Where(s =>
                s.IsActive
                && s.NetworkId.HasValue
                && companyNetworkIds.Contains(s.NetworkId.Value))
            .Select(s => s.Id)
            .ToHashSetAsync(ct);

        List<int> homeIds = await _db.Clients
            .AsNoTracking()
            .Where(c =>
                c.NetworkId.HasValue
                && companyNetworkIds.Contains(c.NetworkId.Value)
                && c.MikroTikServerId.HasValue)
            .Select(c => c.MikroTikServerId!.Value)
            .Distinct()
            .ToListAsync(ct);

        List<int> servingIds = await _db.Clients
            .AsNoTracking()
            .Where(c =>
                c.NetworkId.HasValue
                && companyNetworkIds.Contains(c.NetworkId.Value)
                && c.ActiveServingServerId.HasValue)
            .Select(c => c.ActiveServingServerId!.Value)
            .Distinct()
            .ToListAsync(ct);

        List<int> assigned = homeIds.Concat(servingIds).Distinct().ToList();

        HashSet<int> activeAssigned = await _db.MikroTikServers
            .AsNoTracking()
            .Where(s => s.IsActive && assigned.Contains(s.Id))
            .Select(s => s.Id)
            .ToHashSetAsync(ct);

        serverIds.UnionWith(activeAssigned);
        return serverIds;
    }

    private async Task WaitForCompanyReadyAsync(
        int companyScopeId,
        TimeSpan wait,
        CancellationToken ct,
        DateTimeOffset? newerThan = null)
    {
        if (wait <= TimeSpan.Zero)
        {
            return;
        }

        using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(wait);
        while (!cts.IsCancellationRequested)
        {
            if (_store.TryGetCompanySnapshot(companyScopeId, out CompanyLiveConnectionSnapshot? snapshot)
                && snapshot is { Ready: true }
                && (!newerThan.HasValue || snapshot.CapturedAt >= newerThan.Value))
            {
                return;
            }

            try
            {
                await Task.Delay(100, cts.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

}
