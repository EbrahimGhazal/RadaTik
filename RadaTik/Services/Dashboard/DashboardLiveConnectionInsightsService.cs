using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Services.Clients;

namespace RadaTik.Services.Dashboard;

public sealed class DashboardLiveConnectionInsightsService(
    ApplicationDbContext db,
    IClientLiveConnectionStore liveConnectionStore,
    IClientLiveConnectionRefreshService liveConnectionRefresh,
    IServiceScopeFactory scopeFactory,
    ILogger<DashboardLiveConnectionInsightsService> logger)
    : IDashboardLiveConnectionInsightsService
{
    public async Task<DashboardLiveConnectionInsights> GetAsync(int networkId, CancellationToken ct = default)
    {
        List<int> companyNetworkIds = await PricingChargeHelper.GetCompanyScopeNetworkIdsForSelectedAsync(
            db,
            networkId,
            ct);
        if (companyNetworkIds.Count == 0)
        {
            companyNetworkIds = [networkId];
        }

        int cacheScopeId = companyNetworkIds[0];

        ClientLiveConnectionStatus status = await EnsureSnapshotAsync(networkId, cacheScopeId, ct);

        List<ClientRow> clients = await db.Clients
            .AsNoTracking()
            .Where(c => c.NetworkId == networkId)
            .Select(c => new ClientRow(
                c.Id,
                c.UserName,
                c.IsActive,
                c.MikroTikServerId,
                c.ActiveServingServerId,
                c.LastSeenOnlineUtc))
            .ToListAsync(ct);

        List<ServerRow> servers = await db.MikroTikServers
            .AsNoTracking()
            .Where(s => s.NetworkId == networkId && s.IsActive)
            .OrderBy(s => s.Name)
            .Select(s => new ServerRow(s.Id, s.Name))
            .ToListAsync(ct);

        HashSet<int> connectedIds = status.Ready ? status.ConnectedClientIds : [];
        DateTime nowUtc = DateTime.UtcNow;
        int total = clients.Count;
        int inactive = clients.Count(c => !c.IsActive);
        int connected = clients.Count(c => c.IsActive && connectedIds.Contains(c.Id));
        int disconnected = clients.Count(c => c.IsActive && !connectedIds.Contains(c.Id));

        int offlineOver1 = 0;
        int offlineOver2 = 0;
        int offlineOver3 = 0;
        int offlineUnknown = 0;
        if (status.Ready)
        {
            foreach (ClientRow client in clients)
            {
                if (!client.IsActive || connectedIds.Contains(client.Id))
                {
                    continue;
                }

                if (!client.LastSeenOnlineUtc.HasValue)
                {
                    offlineUnknown++;
                    continue;
                }

                if (ClientOfflineDuration.IsOfflineAtLeast(
                        true, false, client.LastSeenOnlineUtc, 3, nowUtc))
                {
                    offlineOver3++;
                    offlineOver2++;
                    offlineOver1++;
                }
                else if (ClientOfflineDuration.IsOfflineAtLeast(
                             true, false, client.LastSeenOnlineUtc, 2, nowUtc))
                {
                    offlineOver2++;
                    offlineOver1++;
                }
                else if (ClientOfflineDuration.IsOfflineAtLeast(
                             true, false, client.LastSeenOnlineUtc, 1, nowUtc))
                {
                    offlineOver1++;
                }
            }
        }

        Dictionary<int, HashSet<int>> connectedByClient = [];
        if (status.Ready && servers.Count > 0)
        {
            HashSet<int> serverIds = servers.Select(s => s.Id).ToHashSet();
            IReadOnlyDictionary<int, IReadOnlyCollection<string>> namesByServer =
                liveConnectionStore.GetUsableSessionNames(serverIds);
            Dictionary<int, IReadOnlyCollection<string>> normalized = namesByServer.ToDictionary(
                pair => pair.Key,
                pair => (IReadOnlyCollection<string>)pair.Value
                    .Select(ClientLiveConnectionMatcher.NormalizeUserName)
                    .Where(name => name.Length > 0)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase));

            List<Client> matchClients = clients
                .Select(c => new Client
                {
                    Id = c.Id,
                    UserName = c.UserName,
                    IsActive = c.IsActive,
                    MikroTikServerId = c.MikroTikServerId,
                    ActiveServingServerId = c.ActiveServingServerId
                })
                .ToList();

            connectedByClient = ClientLiveConnectionMatcher.MatchClientServers(matchClients, normalized);
        }

        List<DashboardServerLiveConnectionInsight> serverInsights = [];
        foreach (ServerRow server in servers)
        {
            List<ClientRow> assigned = clients
                .Where(c => c.MikroTikServerId == server.Id || c.ActiveServingServerId == server.Id)
                .ToList();
            // تجنّب العد المزدوج إذا كان الأساسي والفعّال نفس السيرفر
            HashSet<int> assignedIds = assigned.Select(c => c.Id).ToHashSet();
            List<ClientRow> distinctAssigned = clients.Where(c => assignedIds.Contains(c.Id)).ToList();

            // استدعِ IsCircuitOpen أولاً لتصفية قاطع منتهٍ وإسقاط لقطة الفشل العالقة.
            bool circuitOpen = liveConnectionStore.IsCircuitOpen(server.Id);
            bool hasSnapshot = liveConnectionStore.TryGetServerSnapshot(server.Id, out ServerPppSessionsSnapshot? snap);
            // غير معروف بعد (لا لقطة) أو بعد تهدئة القاطع يُعامل كمتاح — لا توسّم الرمل وغيره «خارج الخدمة» بعد انقطاع عابر.
            bool reachable = !circuitOpen && (!hasSnapshot || snap is { Succeeded: true });
            DateTimeOffset? capturedAt = hasSnapshot ? snap?.CapturedAt : null;

            int serverInactive = distinctAssigned.Count(c => !c.IsActive);
            int serverConnected = distinctAssigned.Count(c =>
                c.IsActive
                && connectedByClient.TryGetValue(c.Id, out HashSet<int>? onServers)
                && onServers.Contains(server.Id));
            int serverDisconnected = distinctAssigned.Count(c =>
                c.IsActive
                && !(connectedByClient.TryGetValue(c.Id, out HashSet<int>? onServers)
                     && onServers.Contains(server.Id)));

            serverInsights.Add(new DashboardServerLiveConnectionInsight
            {
                ServerId = server.Id,
                ServerName = string.IsNullOrWhiteSpace(server.Name) ? $"سيرفر {server.Id}" : server.Name,
                TotalClients = assignedIds.Count,
                ConnectedClients = serverConnected,
                DisconnectedClients = serverDisconnected,
                InactiveClients = serverInactive,
                Reachable = reachable,
                CapturedAt = capturedAt
            });
        }

        return new DashboardLiveConnectionInsights
        {
            Ready = status.Ready,
            CapturedAt = status.CapturedAt,
            TotalClients = total,
            ConnectedClients = connected,
            DisconnectedClients = disconnected,
            InactiveClients = inactive,
            OfflineOver1Day = offlineOver1,
            OfflineOver2Days = offlineOver2,
            OfflineOver3Days = offlineOver3,
            OfflineUnknownDuration = offlineUnknown,
            Servers = serverInsights
        };
    }

    private async Task<ClientLiveConnectionStatus> EnsureSnapshotAsync(
        int networkId,
        int cacheScopeId,
        CancellationToken ct)
    {
        if (liveConnectionStore.TryGetCompanySnapshot(cacheScopeId, out CompanyLiveConnectionSnapshot? cached)
            && cached is { Ready: true })
        {
            if (ClientLiveConnectionRefreshService.IsStale(cached))
            {
                KickRefreshInNewScope(networkId);
            }

            return new ClientLiveConnectionStatus
            {
                Ready = true,
                ConnectedClientIds = cached.ConnectedClientIds,
                CapturedAt = cached.CapturedAt
            };
        }

        try
        {
            await liveConnectionRefresh.RefreshCompanyAsync(
                networkId,
                force: false,
                waitBudget: ClientLiveConnectionRefreshService.RequestWaitBudget,
                ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "تعذر تحديث كاش الاتصال الحي للوحة التحكم {NetworkId}", networkId);
        }

        if (liveConnectionStore.TryGetCompanySnapshot(cacheScopeId, out CompanyLiveConnectionSnapshot? snapshot)
            && snapshot != null)
        {
            return new ClientLiveConnectionStatus
            {
                Ready = snapshot.Ready,
                ConnectedClientIds = snapshot.ConnectedClientIds,
                CapturedAt = snapshot.CapturedAt
            };
        }

        return new ClientLiveConnectionStatus { Ready = false, ConnectedClientIds = [] };
    }

    /// <summary>
    /// تحديث خلفي في نطاق DI منفصل حتى لا يتشارك DbContext مع طلب لوحة التحكم.
    /// </summary>
    private void KickRefreshInNewScope(int networkId)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                using IServiceScope scope = scopeFactory.CreateScope();
                IClientLiveConnectionRefreshService refresh =
                    scope.ServiceProvider.GetRequiredService<IClientLiveConnectionRefreshService>();
                await refresh.RefreshCompanyAsync(
                    networkId,
                    force: false,
                    waitBudget: TimeSpan.Zero,
                    CancellationToken.None);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "فشل تحديث خلفي لكاش الاتصال في لوحة التحكم {NetworkId}", networkId);
            }
        });
    }

    private sealed record ClientRow(
        int Id,
        string? UserName,
        bool IsActive,
        int? MikroTikServerId,
        int? ActiveServingServerId,
        DateTime? LastSeenOnlineUtc);

    private sealed record ServerRow(int Id, string Name);
}
