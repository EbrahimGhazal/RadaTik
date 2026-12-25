using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RadaTik.Constants;
using RadaTik.Data;
using RadaTik.Domain.Common;
using RadaTik.Security;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Services.MikroTik;

namespace RadaTik.Services.Clients;

public sealed class ClientListQueryService(
    ApplicationDbContext context,
    UserManager<ApplicationUser> userManager,
    IPermissionService permissionService,
    IClientRenewalGuardService renewalGuardService,
    IClientPendingApprovalQueryService pendingApprovalQuery,
    IMikroTikPppoeUserService mikroTikPppoe,
    IClientLiveConnectionStore liveConnectionStore,
    IClientLiveConnectionRefreshService liveConnectionRefresh,
    IClientIndexStatsService indexStats,
    IServiceScopeFactory scopeFactory,
    ILogger<ClientListQueryService> logger)
    : ApplicationServiceBase(context), IClientListQueryService
{
    private readonly UserManager<ApplicationUser> _userManager = userManager;
    private readonly IPermissionService _permissionService = permissionService;
    private readonly IClientRenewalGuardService _renewalGuard = renewalGuardService;
    private readonly IClientPendingApprovalQueryService _pendingApproval = pendingApprovalQuery;
    private readonly IMikroTikPppoeUserService _mikroTik = mikroTikPppoe;
    private readonly IClientLiveConnectionStore _liveConnectionStore = liveConnectionStore;
    private readonly IClientLiveConnectionRefreshService _liveConnectionRefresh = liveConnectionRefresh;
    private readonly IClientIndexStatsService _indexStats = indexStats;
    private readonly IServiceScopeFactory _scopeFactory = scopeFactory;
    private readonly ILogger<ClientListQueryService> _logger = logger;

    private static readonly string[] IndexPermissionKeys =
    [
        "Clients.Create",
        "Clients.Edit",
        "Clients.Delete",
        "Clients.ImportFromServer",
        "Clients.ImportInfo",
        "Clients.Freeze",
        "Clients.Renew",
        "Clients.CourtesyExtend",
        "Clients.ChangeSpeed",
        "Clients.SetExpiration",
        "Clients.CopyToTower",
        "Clients.WalletTopUp",
        "Clients.Export",
        "Clients.View",
        "Clients.ManageVip",
        "Clients.RevealPasswords",
        "Clients.SyncMikroTik"
    ];

    public Task<ClientIndexPageModel> BuildIndexPageAsync(
        ApplicationUser user,
        ClaimsPrincipal principal,
        IReadOnlyList<string> userRoles,
        int? selectedNetworkId,
        ClientIndexListQuery? query = null,
        CancellationToken ct = default) =>
        BuildIndexPageCoreAsync(
            user,
            principal,
            userRoles,
            selectedNetworkId,
            query ?? new ClientIndexListQuery(),
            includeShellData: true,
            includePageClients: true,
            ct);

    public Task<ClientIndexPageModel> BuildIndexRowsWindowAsync(
        ApplicationUser user,
        ClaimsPrincipal principal,
        IReadOnlyList<string> userRoles,
        int? selectedNetworkId,
        ClientIndexListQuery query,
        CancellationToken ct = default) =>
        BuildIndexPageCoreAsync(
            user,
            principal,
            userRoles,
            selectedNetworkId,
            query,
            includeShellData: false,
            includePageClients: true,
            ct);

    public async Task<IReadOnlyList<ClientIndexMatchItem>> GetMatchingClientsAsync(
        ApplicationUser user,
        ClaimsPrincipal principal,
        IReadOnlyList<string> userRoles,
        int? selectedNetworkId,
        ClientIndexListQuery query,
        CancellationToken ct = default)
    {
        ClientIndexPageModel page = await BuildIndexPageCoreAsync(
            user,
            principal,
            userRoles,
            selectedNetworkId,
            query,
            includeShellData: false,
            includePageClients: false,
            ct);

        return page.Access == ClientListAccessOutcome.Ok ? page.MatchItems : [];
    }

    public async Task<IReadOnlyList<ClientPresenceServerItem>> GetPresenceServersAsync(
        int clientId,
        CancellationToken ct = default)
    {
        if (clientId <= 0)
        {
            return [];
        }

        var home = await Db.Clients.AsNoTracking()
            .Where(c => c.Id == clientId)
            .Select(c => new
            {
                c.MikroTikServerId,
                HomeName = c.MikroTikServer != null ? c.MikroTikServer.Name : null,
                c.ActiveServingServerId
            })
            .FirstOrDefaultAsync(ct);

        if (home is null)
        {
            return [];
        }

        Dictionary<int, string> map = new();

        void Add(int? sid, string? name)
        {
            if (sid is int id && id > 0 && !map.ContainsKey(id))
            {
                map[id] = string.IsNullOrWhiteSpace(name) ? ("#" + id) : name!;
            }
        }

        Add(home.MikroTikServerId, home.HomeName);
        Add(home.ActiveServingServerId, null);

        var presence = await Db.ClientServerPresences.AsNoTracking()
            .Where(p => p.ClientId == clientId)
            .Select(p => new
            {
                p.MikroTikServerId,
                Name = p.MikroTikServer != null ? p.MikroTikServer.Name : null
            })
            .ToListAsync(ct);

        foreach (var p in presence)
        {
            Add(p.MikroTikServerId, p.Name);
        }

        List<int> missingNames = map.Where(kv => kv.Value.StartsWith("#", StringComparison.Ordinal))
            .Select(kv => kv.Key)
            .ToList();
        if (missingNames.Count > 0)
        {
            Dictionary<int, string> names = await Db.MikroTikServers.AsNoTracking()
                .Where(s => missingNames.Contains(s.Id))
                .ToDictionaryAsync(s => s.Id, s => s.Name ?? ("#" + s.Id), ct);
            foreach (KeyValuePair<int, string> kv in names)
            {
                map[kv.Key] = kv.Value;
            }
        }

        return map.OrderBy(kv => kv.Key)
            .Select(kv => new ClientPresenceServerItem { Id = kv.Key, Name = kv.Value })
            .ToList();
    }

    private async Task<ClientIndexPageModel> BuildIndexPageCoreAsync(
        ApplicationUser user,
        ClaimsPrincipal principal,
        IReadOnlyList<string> userRoles,
        int? selectedNetworkId,
        ClientIndexListQuery query,
        bool includeShellData,
        bool includePageClients,
        CancellationToken ct)
    {
        bool isEmployee = userRoles.Contains(RoleNames.CompanyEmployee) ||
                          userRoles.Contains(RoleNames.EmployeeLegacy);
        bool isClientOnly = userRoles.Contains(RoleNames.Client) && !isEmployee &&
                            !userRoles.Contains(RoleNames.NetworkAdministrator);

        IQueryable<Client> filtered = Db.Clients.AsNoTracking();

        List<int> companyNetworkIds = [];
        if (isClientOnly)
        {
            if (user.ClientId == null)
            {
                filtered = filtered.Where(c => false);
            }
            else
            {
                filtered = filtered.Where(c => c.Id == user.ClientId);
            }
        }
        else
        {
            if (!await _permissionService.HasPermissionAsync(principal, "Clients.View"))
            {
                return new ClientIndexPageModel { Access = ClientListAccessOutcome.Forbidden };
            }

            if (!selectedNetworkId.HasValue)
            {
                return new ClientIndexPageModel { Access = ClientListAccessOutcome.RequiresNetworkSelection };
            }

            companyNetworkIds = await PricingChargeHelper.GetCompanyScopeNetworkIdsForSelectedAsync(
                Db,
                selectedNetworkId.Value,
                ct);
            filtered = filtered.Where(c => c.NetworkId.HasValue && companyNetworkIds.Contains(c.NetworkId.Value));
        }

        // إسقاط خفيف لكل المشتركين: إحصائيات + بحث/فلتر/ترتيب بدون Includes الثقيلة.
        var rawLight = await filtered
            .Select(c => new
            {
                c.Id,
                c.Name,
                c.PhoneNumber,
                c.UserName,
                c.SID,
                c.IsActive,
                c.IsVip,
                c.IsCrossServerDuplicate,
                c.CreatedDate,
                c.LastSeenOnlineUtc,
                c.LastRenewalDate,
                c.AccountExpirationDate,
                c.ServiceStartDate,
                c.LastCourtesyExtensionAt,
                c.ScheduledInstallationDate,
                c.MikroTikServerId,
                c.ActiveServingServerId,
                c.ReceiverId,
                ReceiverName = c.Receiver != null ? c.Receiver.Name : null,
                SectorName = c.Receiver != null && c.Receiver.Sector != null ? c.Receiver.Sector.Name : null,
                ServerName = c.MikroTikServer != null ? c.MikroTikServer.Name : null,
                c.ProfileName,
                ProfilePrice = c.Profile != null ? c.Profile.Price : 0m,
                c.Address,
                c.Building,
                c.Floor,
                c.PowerSource,
                ProfileDownload = c.Profile != null ? (int?)c.Profile.DownloadSpeed : null,
                ProfileDownloadUnit = c.Profile != null ? (SpeedUnit?)c.Profile.DownloadSpeedUnit : null,
                ProfileUpload = c.Profile != null ? c.Profile.UploadSpeed : null,
                ProfileUploadUnit = c.Profile != null ? c.Profile.UploadSpeedUnit : null
            })
            .ToListAsync(ct);

        List<int> rawIds = rawLight.Select(c => c.Id).ToList();
        HashSet<int> openInstallIds = [];
        if (rawIds.Count > 0)
        {
            List<int> openInstallClientIds = await Db.SubscriberInstallationInvoices.AsNoTracking()
                .Where(i => rawIds.Contains(i.ClientId)
                    && i.Kind == SubscriberInstallationInvoiceKind.InitialSetup
                    && (i.Status == SubscriberInstallationInvoiceStatus.Draft
                        || i.Status == SubscriberInstallationInvoiceStatus.PendingWalletPayment
                        || i.Status == SubscriberInstallationInvoiceStatus.PartiallyPaid))
                .Select(i => i.ClientId)
                .Distinct()
                .ToListAsync(ct);
            openInstallIds = openInstallClientIds.ToHashSet();
        }

        DateTime today = AppClock.Today;
        List<ClientIndexLightRow> lightRows = rawLight.Select(c =>
        {
            DateTime dueDate = ClientInstallationTaskRules.ResolveDueDate(c.CreatedDate, c.ScheduledInstallationDate);
            return new ClientIndexLightRow
            {
                Id = c.Id,
                Name = c.Name,
                PhoneNumber = c.PhoneNumber,
                UserName = c.UserName,
                Sid = c.SID,
                IsActive = c.IsActive,
                IsVip = c.IsVip,
                IsCrossServerDuplicate = c.IsCrossServerDuplicate,
                CreatedDate = c.CreatedDate,
                LastSeenOnlineUtc = c.LastSeenOnlineUtc,
                LastRenewalDate = c.LastRenewalDate,
                AccountExpirationDate = c.AccountExpirationDate,
                ServiceStartDate = c.ServiceStartDate,
                LastCourtesyExtensionAt = c.LastCourtesyExtensionAt,
                ScheduledInstallationDate = c.ScheduledInstallationDate,
                IsOverdueInstallation = openInstallIds.Contains(c.Id) && dueDate.Date < today,
                MikroTikServerId = c.MikroTikServerId,
                ActiveServingServerId = c.ActiveServingServerId,
                ReceiverId = c.ReceiverId,
                ReceiverName = c.ReceiverName,
                SectorName = c.SectorName,
                ServerName = c.ServerName,
                ProfileName = c.ProfileName,
                ProfilePrice = c.ProfilePrice,
                Address = c.Address,
                Building = c.Building,
                Floor = c.Floor,
                PowerSource = c.PowerSource,
                DownloadMbps = ToMbps(c.ProfileDownload, c.ProfileDownloadUnit),
                UploadMbps = ToMbps(c.ProfileUpload ?? c.ProfileDownload, c.ProfileUploadUnit ?? c.ProfileDownloadUnit)
            };
        }).ToList();

        int totalCount = lightRows.Count;
        List<int> allIds = lightRows.Select(r => r.Id).ToList();

        if (allIds.Count > 0)
        {
            Dictionary<int, string> allDbAccounts = await Db.Users
                .Where(u => u.ClientId.HasValue && allIds.Contains(u.ClientId.Value))
                .Select(u => new { ClientId = u.ClientId!.Value, u.UserName })
                .ToDictionaryAsync(x => x.ClientId, x => x.UserName ?? string.Empty, ct);
            foreach (ClientIndexLightRow row in lightRows)
            {
                if (allDbAccounts.TryGetValue(row.Id, out string? dbName))
                {
                    row.DbAccount = dbName ?? "";
                }
            }
        }

        HashSet<int> multiPresenceIds = await LoadMultiPresenceClientIdsAsync(allIds, lightRows
            .Select(r => (r.Id, r.MikroTikServerId, r.ActiveServingServerId, r.IsCrossServerDuplicate))
            .ToList(), ct);

        HashSet<int> pendingIds = selectedNetworkId.HasValue
            ? await _pendingApproval.GetPendingClientIdsAsync(selectedNetworkId.Value, ct)
            : [];

        int? connectionScopeId = selectedNetworkId;
        if (companyNetworkIds.Count > 0)
        {
            connectionScopeId = companyNetworkIds[0];
        }

        HashSet<int> connectedIds = [];
        bool connectionsReady = false;
        if (connectionScopeId.HasValue &&
            _liveConnectionStore.TryGetCompanySnapshot(connectionScopeId.Value, out CompanyLiveConnectionSnapshot? cached) &&
            cached is { Ready: true })
        {
            connectedIds = cached.ConnectedClientIds;
            connectionsReady = true;
            if (selectedNetworkId.HasValue
                && ClientLiveConnectionRefreshService.IsStale(cached)
                && includeShellData)
            {
                KickCompanyRefresh(selectedNetworkId.Value);
            }
        }
        else if (selectedNetworkId.HasValue && includeShellData)
        {
            KickCompanyRefresh(selectedNetworkId.Value);
        }

        DateTime offlineUtcNow = DateTime.UtcNow;
        DateTime startOfMonth = new(AppClock.Now.Year, AppClock.Now.Month, 1);
        ClientIndexListStats stats = _indexStats.Build(
            lightRows,
            multiPresenceIds,
            connectedIds,
            connectionsReady,
            offlineUtcNow,
            startOfMonth);

        List<ClientIndexLightRow> matchedRows = ClientIndexListFilter.Apply(
            lightRows,
            query,
            connectedIds,
            multiPresenceIds,
            startOfMonth,
            offlineUtcNow);
        int matchedCount = matchedRows.Count;
        int skip = Math.Max(0, query.Skip);
        int take = query.Take <= 0 ? ClientIndexListFilter.AllPageCap : Math.Min(query.Take, ClientIndexListFilter.AllPageCap);
        if (skip >= matchedCount && matchedCount > 0)
        {
            skip = Math.Max(0, ((matchedCount - 1) / Math.Max(1, take)) * take);
        }

        List<ClientIndexMatchItem> matchItems = matchedRows.Select(r => new ClientIndexMatchItem
        {
            Id = r.Id,
            Name = r.Name ?? r.UserName ?? ("#" + r.Id),
            ProfilePrice = r.ProfilePrice,
            ServerId = r.MikroTikServerId?.ToString() ?? "",
            ServingServerId = r.ActiveServingServerId?.ToString() ?? "",
            ServerName = r.ServerName ?? "",
            Connected = connectedIds.Contains(r.Id)
        }).ToList();

        List<int> pageIds = includePageClients
            ? matchedRows.Skip(skip).Take(take).Select(r => r.Id).ToList()
            : [];
        List<Client> clients = [];
        if (pageIds.Count > 0)
        {
            // بدون ServerPresences: أول رسم أخف؛ الحضور يُجلب عند الحاجة.
            List<Client> loaded = await Db.Clients
                .AsNoTracking()
                .AsSplitQuery()
                .Where(c => pageIds.Contains(c.Id))
                .Include(c => c.Receiver)
                    .ThenInclude(r => r!.Sector)
                .Include(c => c.MikroTikServer)
                .Include(c => c.ActiveServingServer)
                .Include(c => c.Profile)
                .ToListAsync(ct);

            Dictionary<int, Client> byId = loaded.ToDictionary(c => c.Id);
            clients = pageIds.Where(byId.ContainsKey).Select(id => byId[id]).ToList();
        }

        List<int> pageClientIds = clients.Select(c => c.Id).ToList();
        Dictionary<int, string> dbAccountMap = pageClientIds.Count == 0
            ? new Dictionary<int, string>()
            : await Db.Users
                .Where(u => u.ClientId.HasValue && pageClientIds.Contains(u.ClientId.Value))
                .Select(u => new { ClientId = u.ClientId!.Value, u.UserName })
                .ToDictionaryAsync(x => x.ClientId, x => x.UserName ?? string.Empty, ct);

        // الصلاحيات لازمة أيضاً لدفعة «تحميل المزيد» حتى تُحقَن نماذج الإجراءات في الصفوف.
        IReadOnlyDictionary<string, bool> permissions = await LoadIndexPermissionsAsync(principal);

        IReadOnlyList<ClientCopyTargetServerItem> copyTargets = [];
        List<Network> networks = [];
        if (includeShellData)
        {
            networks = await NetworkHelper.GetAvailableNetworksAsync(Db, user, _userManager);
            if (selectedNetworkId.HasValue && companyNetworkIds.Count > 0)
            {
                copyTargets = await Db.MikroTikServers.AsNoTracking()
                    .Where(s =>
                        s.IsActive
                        && s.NetworkId.HasValue
                        && companyNetworkIds.Contains(s.NetworkId.Value))
                    .OrderBy(s => s.Name)
                    .Select(s => new ClientCopyTargetServerItem
                    {
                        Id = s.Id,
                        Name = s.Name,
                        Host = s.Host
                    })
                    .ToListAsync(ct);
            }
        }

        return new ClientIndexPageModel
        {
            Access = ClientListAccessOutcome.Ok,
            Clients = clients,
            DbAccountMap = dbAccountMap,
            PendingClientIds = pendingIds,
            ConnectedClientIds = connectedIds,
            ConnectionsReady = connectionsReady,
            AvailableNetworks = networks,
            CurrentNetworkId = selectedNetworkId,
            CopyTargetServers = copyTargets,
            MultiPresenceClientIds = multiPresenceIds,
            OverdueInstallationClientIds = lightRows.Where(r => r.IsOverdueInstallation).Select(r => r.Id).ToHashSet(),
            TotalCount = totalCount,
            MatchedCount = matchedCount,
            Skip = skip,
            Take = take,
            Page = query.Page > 0 ? query.Page : 1,
            PageSize = query.PageSize,
            Stats = stats,
            MatchItems = matchItems,
            PagePermissions = permissions
        };
    }

    private async Task<IReadOnlyDictionary<string, bool>> LoadIndexPermissionsAsync(ClaimsPrincipal principal)
    {
        Dictionary<string, bool> result = new(StringComparer.OrdinalIgnoreCase);
        if (principal.IsInRole(RoleNames.SystemAdministrator) || principal.IsInRole(RoleNames.NetworkAdministrator))
        {
            foreach (string key in IndexPermissionKeys)
            {
                result[key] = true;
            }

            return result;
        }

        foreach (string key in IndexPermissionKeys)
        {
            result[key] = await _permissionService.HasPermissionAsync(principal, key);
        }

        return result;
    }

    private async Task<HashSet<int>> LoadMultiPresenceClientIdsAsync(
        List<int> allIds,
        List<(int Id, int? MikroTikServerId, int? ActiveServingServerId, bool IsCrossServerDuplicate)> light,
        CancellationToken ct)
    {
        HashSet<int> multi = [];
        foreach ((int id, int? home, int? active, bool cross) in light)
        {
            if (cross
                || (home.HasValue && active.HasValue && home.Value != active.Value))
            {
                multi.Add(id);
            }
        }

        if (allIds.Count == 0)
        {
            return multi;
        }

        // دفعات لتفادي حدود SQL عند الشبكات الكبيرة
        const int chunkSize = 2000;
        for (int i = 0; i < allIds.Count; i += chunkSize)
        {
            List<int> chunk = allIds.Skip(i).Take(chunkSize).ToList();
            List<int> multiFromPresence = await Db.ClientServerPresences.AsNoTracking()
                .Where(p => chunk.Contains(p.ClientId))
                .GroupBy(p => p.ClientId)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToListAsync(ct);
            foreach (int id in multiFromPresence)
            {
                multi.Add(id);
            }
        }

        return multi;
    }


    private static decimal ToMbps(int? speed, SpeedUnit? unit)
    {
        if (!speed.HasValue || speed.Value <= 0)
        {
            return 0m;
        }

        return (unit ?? SpeedUnit.Mbps) switch
        {
            SpeedUnit.Kbps => speed.Value / 1000m,
            SpeedUnit.Mbps => speed.Value,
            SpeedUnit.Gbps => speed.Value * 1000m,
            _ => speed.Value
        };
    }

    private void KickCompanyRefresh(int networkId)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await using AsyncServiceScope scope = _scopeFactory.CreateAsyncScope();
                IClientLiveConnectionRefreshService refresh = scope.ServiceProvider.GetRequiredService<IClientLiveConnectionRefreshService>();
                await refresh.RefreshCompanyAsync(
                    networkId,
                    force: false,
                    waitBudget: TimeSpan.Zero,
                    CancellationToken.None);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "فشل تسخين كاش حالة الاتصال للشبكة {NetworkId}", networkId);
            }
        });
    }

    public async Task<HashSet<int>> GetLiveConnectedClientIdsAsync(
        int networkId,
        bool forceRefresh = false,
        CancellationToken ct = default)
    {
        ClientLiveConnectionStatus status = await GetLiveConnectionStatusAsync(networkId, forceRefresh, ct);
        return status.ConnectedClientIds;
    }

    public async Task<ClientLiveConnectionStatus> GetLiveConnectionStatusAsync(
        int networkId,
        bool forceRefresh = false,
        CancellationToken ct = default)
    {
        List<int> companyNetworkIds = await PricingChargeHelper.GetCompanyScopeNetworkIdsForSelectedAsync(
            Db,
            networkId,
            ct);
        int cacheScopeId = companyNetworkIds.Count > 0 ? companyNetworkIds[0] : networkId;

        if (!forceRefresh &&
            _liveConnectionStore.TryGetCompanySnapshot(cacheScopeId, out CompanyLiveConnectionSnapshot? cached) &&
            cached is { Ready: true })
        {
            if (!ClientLiveConnectionRefreshService.IsStale(cached))
            {
                return ToStatus(cached);
            }

            // لقطة جاهزة لكنها قديمة: أعد للواجهة فوراً وشغّل تحديثاً خلفياً.
            await _liveConnectionRefresh.RefreshCompanyAsync(
                networkId,
                force: false,
                waitBudget: TimeSpan.Zero,
                ct);
            return ToStatus(cached);
        }

        TimeSpan waitBudget = forceRefresh
            ? ClientLiveConnectionRefreshService.ForceRefreshWaitBudget
            : ClientLiveConnectionRefreshService.RequestWaitBudget;
        await _liveConnectionRefresh.RefreshCompanyAsync(networkId, forceRefresh, waitBudget, ct);

        if (_liveConnectionStore.TryGetCompanySnapshot(cacheScopeId, out CompanyLiveConnectionSnapshot? snapshot) &&
            snapshot != null)
        {
            return ToStatus(snapshot);
        }

        return new ClientLiveConnectionStatus { Ready = false, ConnectedClientIds = [] };
    }

    public async Task<ClientLiveSessionInfo> GetClientLiveSessionAsync(
        int networkId,
        Client client,
        bool forceRefresh = false,
        CancellationToken ct = default)
    {
        ClientLiveConnectionStatus status = await GetLiveConnectionStatusAsync(networkId, forceRefresh, ct);
        bool isConnected = status.Ready && status.ConnectedClientIds.Contains(client.Id);
        if (!isConnected || string.IsNullOrWhiteSpace(client.UserName))
        {
            return new ClientLiveSessionInfo
            {
                Ready = status.Ready,
                IsConnected = isConnected,
                CapturedAt = status.CapturedAt
            };
        }

        List<int> companyNetworkIds = await PricingChargeHelper.GetCompanyScopeNetworkIdsForSelectedAsync(
            Db,
            networkId,
            ct);
        if (companyNetworkIds.Count == 0)
        {
            companyNetworkIds = [networkId];
        }

        HashSet<int> serverIds = await Db.MikroTikServers
            .AsNoTracking()
            .Where(s =>
                s.IsActive
                && s.NetworkId.HasValue
                && companyNetworkIds.Contains(s.NetworkId.Value))
            .Select(s => s.Id)
            .ToHashSetAsync(ct);

        if (client.MikroTikServerId is int homeId)
        {
            serverIds.Add(homeId);
        }

        if (client.ActiveServingServerId is int servingId)
        {
            serverIds.Add(servingId);
        }

        IReadOnlyDictionary<int, IReadOnlyCollection<string>> namesByServer =
            _liveConnectionStore.GetUsableSessionNames(serverIds);
        Dictionary<int, IReadOnlyCollection<string>> normalized = namesByServer.ToDictionary(
            pair => pair.Key,
            pair => (IReadOnlyCollection<string>)pair.Value
                .Select(ClientLiveConnectionMatcher.NormalizeUserName)
                .Where(name => name.Length > 0)
                .ToHashSet(StringComparer.OrdinalIgnoreCase));

        Dictionary<int, HashSet<int>> matched = ClientLiveConnectionMatcher.MatchClientServers(
            [
                new Client
                {
                    Id = client.Id,
                    UserName = client.UserName,
                    MikroTikServerId = client.MikroTikServerId,
                    ActiveServingServerId = client.ActiveServingServerId,
                    IsActive = client.IsActive
                }
            ],
            normalized);

        List<int> connectedServerIds = matched.TryGetValue(client.Id, out HashSet<int>? ids)
            ? ids.OrderBy(id => id).ToList()
            : [];

        List<string> serverNames = [];
        if (connectedServerIds.Count > 0)
        {
            Dictionary<int, string> nameMap = await Db.MikroTikServers
                .AsNoTracking()
                .Where(s => connectedServerIds.Contains(s.Id))
                .Select(s => new { s.Id, s.Name })
                .ToDictionaryAsync(s => s.Id, s => s.Name ?? ("#" + s.Id), ct);

            serverNames = connectedServerIds
                .Select(id => nameMap.TryGetValue(id, out string? name) ? name : ("#" + id))
                .ToList();
        }

        return new ClientLiveSessionInfo
        {
            Ready = status.Ready,
            IsConnected = true,
            ConnectedServerIds = connectedServerIds,
            ConnectedServerNames = serverNames,
            CapturedAt = status.CapturedAt
        };
    }

    private static ClientLiveConnectionStatus ToStatus(CompanyLiveConnectionSnapshot snapshot) =>
        new()
        {
            Ready = snapshot.Ready,
            ConnectedClientIds = snapshot.ConnectedClientIds,
            CapturedAt = snapshot.CapturedAt,
            ConnectedClientServers = snapshot.ConnectedClientServers
                ?? new Dictionary<int, IReadOnlyList<int>>()
        };

    public async Task<ClientDetailsPageModel> BuildDetailsPageAsync(
        int clientId,
        ApplicationUser user,
        ClaimsPrincipal principal,
        IReadOnlyList<string> userRoles,
        bool canLoadMikroTikInfo,
        CancellationToken ct = default)
    {
        bool isEmployee = userRoles.Contains(RoleNames.CompanyEmployee) ||
                          userRoles.Contains(RoleNames.EmployeeLegacy);
        bool isClientOnly = userRoles.Contains(RoleNames.Client) && !isEmployee &&
                            !userRoles.Contains(RoleNames.NetworkAdministrator);

        if (isClientOnly && (user.ClientId == null || user.ClientId != clientId))
        {
            return new ClientDetailsPageModel { Access = ClientListAccessOutcome.Forbidden };
        }

        if (!isClientOnly && !await _permissionService.HasPermissionAsync(principal, "Clients.View"))
        {
            return new ClientDetailsPageModel { Access = ClientListAccessOutcome.Forbidden };
        }

        Client? client = await Db.Clients
            .Include(c => c.Receiver)
            .Include(c => c.MikroTikServer)
            .Include(c => c.ActiveServingServer)
            .Include(c => c.ServerPresences)
                .ThenInclude(p => p.MikroTikServer)
            .Include(c => c.Profile)
            .FirstOrDefaultAsync(m => m.Id == clientId, ct);

        if (client == null)
        {
            return new ClientDetailsPageModel { Access = ClientListAccessOutcome.NotFound };
        }

        bool isPending = false;
        try
        {
            isPending = await _pendingApproval.IsPendingClientApprovalAsync(client, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "تعذر تحديد حالة اعتماد العميل {ClientId}", client.Id);
        }

        string? renewalBlocked = null;
        try
        {
            RenewalBlockResult renewalGuard = await _renewalGuard.CheckBlockingInvoicesAsync(client.Id, ct);
            if (!renewalGuard.CanRenew)
            {
                renewalBlocked =
                    $"لا يمكن تنفيذ التجديد حالياً قبل تسديد جميع فواتير الصيانة المستحقة (عدد الفواتير: {renewalGuard.PendingInvoicesCount}، إجمالي المستحقات: {renewalGuard.TotalOutstanding:N0} ل.س).";
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "تعذر فحص فواتير الصيانة للعميل {ClientId}", client.Id);
        }

        Client? mikrotikInfo = null;
        string? mikrotikError = null;
        bool isClientView = false;

        if (canLoadMikroTikInfo && client.MikroTikServerId.HasValue && !string.IsNullOrEmpty(client.UserName))
        {
            try
            {
                Task<Client?> mikrotikTask = _mikroTik.GetPPPoEUserInfo(client.UserName, client.MikroTikServerId.Value);
                Task timeoutTask = Task.Delay(TimeSpan.FromSeconds(8), ct);
                Task completed = await Task.WhenAny(mikrotikTask, timeoutTask);
                if (completed == mikrotikTask)
                {
                    mikrotikInfo = await mikrotikTask;
                }
                else
                {
                    mikrotikError = "انتهت مهلة جلب بيانات MikroTik. يتم عرض بيانات المشترك المحفوظة.";
                }
            }
            catch (Exception ex)
            {
                mikrotikError = MikroTikErrorFormatter.Format("تعذر جلب بيانات MikroTik", ex.Message);
            }
        }
        else if (!canLoadMikroTikInfo)
        {
            isClientView = true;
        }

        List<ClientTopUpTransaction> recentTopUps = [];
        try
        {
            recentTopUps = await Db.ClientTopUpTransactions
                .Where(t => t.ClientId == client.Id)
                .OrderByDescending(t => t.CreatedAt)
                .Take(10)
                .Include(t => t.CreatedByUser)
                .ToListAsync(ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "تعذر جلب عمليات تغذية الرصيد للعميل {ClientId}", client.Id);
        }

        bool canEditClient = !isClientOnly &&
            await _permissionService.HasPermissionAsync(principal, "Clients.Edit");

        return new ClientDetailsPageModel
        {
            Access = ClientListAccessOutcome.Ok,
            Client = client,
            IsPendingClientApproval = isPending,
            RenewalBlockedMessage = renewalBlocked,
            MikroTikInfo = mikrotikInfo,
            MikroTikError = mikrotikError,
            IsClientView = isClientView,
            IsClientOnly = isClientOnly,
            CanEditClient = canEditClient,
            RecentTopUps = recentTopUps
        };
    }
}
