using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RadaTik.Data;
using RadaTik.Dtos.Traffic;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services.Traffic;

namespace RadaTik.Hubs;

/// <summary>
/// Real-time interface traffic from MikroTik. Groups: Company_{networkId}_{serverId}.
/// SPA role <c>company_manager</c> maps to <see cref="RoleNames.NetworkAdministrator"/>.
/// العميل (<see cref="RoleNames.Client"/>) يُسمح له فقط ببث خادم MikroTik المرتبط بملفه.
/// </summary>
[Authorize(Roles = RoleNames.NetworkAdministrator + "," + RoleNames.Client)]
public sealed class TrafficHub : Hub
{
    public const string TrafficUpdateMethod = "trafficUpdate";
    public const string TrafficErrorMethod = "trafficError";

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ITrafficMonitoringCoordinator _coordinator;
    private readonly ITrafficInterfaceCatalogCache _catalogCache;
    private readonly ITrafficServerCircuitBreaker _circuitBreaker;
    private readonly IOptionsMonitor<TrafficMonitoringOptions> _options;
    private readonly IHubContext<TrafficHub> _hubContext;
    private readonly ILogger<TrafficHub> _logger;

    public TrafficHub(
        IServiceScopeFactory scopeFactory,
        ITrafficMonitoringCoordinator coordinator,
        ITrafficInterfaceCatalogCache catalogCache,
        ITrafficServerCircuitBreaker circuitBreaker,
        IOptionsMonitor<TrafficMonitoringOptions> options,
        IHubContext<TrafficHub> hubContext,
        ILogger<TrafficHub> logger)
    {
        _scopeFactory = scopeFactory;
        _coordinator = coordinator;
        _catalogCache = catalogCache;
        _circuitBreaker = circuitBreaker;
        _options = options;
        _hubContext = hubContext;
        _logger = logger;
    }

    public static string GroupName(int networkId, int serverId) => $"Company_{networkId}_{serverId}";

    /// <summary>
    /// Join streaming for a MikroTik server that belongs to the caller's current network.
    /// </summary>
    public async Task JoinTraffic(int networkId, int mikrotikServerId)
    {
        using IServiceScope scope = _scopeFactory.CreateScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        UserManager<ApplicationUser> userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        HttpContext? http = Context.GetHttpContext();
        if (http == null)
        {
            throw new HubException("Missing HTTP context.");
        }

        ClaimsPrincipal principal = Context.User ?? new ClaimsPrincipal();
        ApplicationUser? user = await userManager.GetUserAsync(principal);
        if (user == null)
        {
            throw new HubException("User not found.");
        }

        if (!await NetworkHelper.IsNetworkAccessibleAsync(http, db, user, networkId))
        {
            throw new HubException("Network is not accessible for this account.");
        }

        Client? clientRow = null;
        if (http.User.IsInRole(RoleNames.Client))
        {
            if (user.ClientId is not int clientEntityId)
            {
                throw new HubException("الحساب غير مرتبط بملف عميل.");
            }

            clientRow = await db.Clients.AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == clientEntityId);

            if (clientRow == null || !clientRow.IsActive)
            {
                throw new HubException("ملف العميل غير متاح أو غير مفعّل.");
            }

            if (clientRow.MikroTikServerId != mikrotikServerId)
            {
                throw new HubException("غير مصرح بمراقبة هذا الخادم.");
            }

            DateTime nowUtc = DateTime.UtcNow;
            ClientTrafficTestSession? lastTest = await db.ClientTrafficTestSessions.AsNoTracking()
                .Where(x => x.ClientId == clientEntityId)
                .OrderByDescending(x => x.StartedAtUtc)
                .FirstOrDefaultAsync();
            if (lastTest == null || nowUtc >= lastTest.StartedAtUtc.AddSeconds(lastTest.DurationSeconds))
            {
                throw new HubException("ابدأ اختبار السرعة أولاً من صفحة سرعتي.");
            }
        }

        MikroTikServer? server = await db.MikroTikServers
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == mikrotikServerId && s.NetworkId == networkId);

        if (server == null || !server.IsActive)
        {
            throw new HubException("MikroTik server not found, inactive, or not in this network.");
        }

        string group = GroupName(networkId, mikrotikServerId);
        await Groups.AddToGroupAsync(Context.ConnectionId, group);
        _coordinator.RegisterClient(Context.ConnectionId, (networkId, mikrotikServerId));

        _logger.LogInformation(
            "Traffic join: user={UserId} connection={ConnectionId} group={Group}",
            user.Id,
            Context.ConnectionId,
            group);

        TrafficInterfaceCatalogDto? catalog = null;
        if (_catalogCache.TryGet(mikrotikServerId, out TrafficInterfaceCatalogDto? cached) && cached != null)
        {
            catalog = cached;
        }
        else
        {
            ITrafficInterfaceCatalogStore catalogStore =
                scope.ServiceProvider.GetRequiredService<ITrafficInterfaceCatalogStore>();
            catalog = await catalogStore.TryLoadAsync(mikrotikServerId);
        }

        // Push cached interface names immediately so the UI can populate checkboxes
        // without waiting for the next broadcast tick / MikroTik round-trip.
        if (catalog != null)
        {
            TrafficSnapshotPayload catalogSnapshot = new TrafficSnapshotPayload
            {
                NetworkId = networkId,
                ServerId = mikrotikServerId,
                ServerName = catalog.ServerName,
                UtcIso = catalog.UpdatedAtUtcIso,
                Interfaces = catalog.Interfaces.Select(i => new InterfaceTrafficLineDto
                {
                    Name = i.Name,
                    Type = i.Type,
                    Running = i.Running,
                    IsBridge = i.IsBridge,
                    MemberOfBridge = i.MemberOfBridge,
                }).ToList(),
            };
            await Clients.Caller.SendAsync(TrafficUpdateMethod, catalogSnapshot);

            if (http.User.IsInRole(RoleNames.Client)
                && clientRow != null
                && !string.IsNullOrWhiteSpace(clientRow.UserName))
            {
                string u = clientRow.UserName.Trim();
                string ul = u.ToLowerInvariant();
                List<string> focusNames =
                [
                    $"<pppoe-{u}>",
                    $"<{u}>",
                    u,
                    $"pppoe-{u}",
                ];
                foreach (var iface in catalog.Interfaces)
                {
                    string n = iface.Name ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(n))
                    {
                        continue;
                    }

                    string nl = n.ToLowerInvariant();
                    if (nl.Contains(ul, StringComparison.Ordinal)
                        || nl.Contains("pppoe-" + ul, StringComparison.Ordinal))
                    {
                        if (!focusNames.Contains(n, StringComparer.OrdinalIgnoreCase))
                        {
                            focusNames.Insert(0, n);
                        }
                    }
                }

                _coordinator.SetFocus(
                    Context.ConnectionId,
                    (networkId, mikrotikServerId),
                    allInterfaces: false,
                    interfaceNames: focusNames,
                    includeDynamicPppoe: true);
            }
            // Prefer suggested uplink so live polling uses monitor-traffic instead of full print.
            else if (_options.CurrentValue.DefaultFocusSuggestedUplink)
            {
                string? uplink = MikroTikTrafficSnapshotReader.SuggestUplinkName(catalog.Interfaces);
                if (!string.IsNullOrWhiteSpace(uplink))
                {
                    _coordinator.SetFocus(
                        Context.ConnectionId,
                        (networkId, mikrotikServerId),
                        allInterfaces: false,
                        interfaceNames: [uplink]);
                }
            }
        }

        if (_circuitBreaker.IsOpen(mikrotikServerId))
        {
            await Clients.Caller.SendAsync(
                TrafficErrorMethod,
                new
                {
                    message = _circuitBreaker.GetClientMessage(mikrotikServerId)
                               ?? TrafficClientErrorMessages.CircuitOpen,
                    stale = true,
                });
            return;
        }

        // Kick an immediate live snapshot for this joiner (fire-and-forget).
        string connectionId = Context.ConnectionId;
        MikroTikServer serverCopy = new MikroTikServer
        {
            Id = server.Id,
            Name = server.Name,
            Host = server.Host,
            Port = server.Port,
            User = server.User,
            Pass = server.Pass,
            NetworkId = server.NetworkId,
            IsActive = server.IsActive,
        };
        TrafficServerFocus joinFocus = _coordinator.GetFocusFor((networkId, mikrotikServerId));
        _ = Task.Run(async () =>
        {
            try
            {
                using IServiceScope snapScope = _scopeFactory.CreateScope();
                MikroTikTrafficSnapshotReader reader =
                    snapScope.ServiceProvider.GetRequiredService<MikroTikTrafficSnapshotReader>();
                TrafficSnapshotPayload snapshot = reader.BuildFocusedSnapshot(
                    serverCopy,
                    networkId,
                    joinFocus);
                _circuitBreaker.RecordSuccess(mikrotikServerId);
                await _hubContext.Clients.Client(connectionId)
                    .SendAsync(TrafficUpdateMethod, snapshot);
            }
            catch (Exception ex)
            {
                _circuitBreaker.RecordFailure(mikrotikServerId);
                _logger.LogDebug(
                    ex,
                    "Immediate traffic snapshot failed for server {ServerId}",
                    mikrotikServerId);
                try
                {
                    await _hubContext.Clients.Client(connectionId).SendAsync(
                        TrafficErrorMethod,
                        new { message = TrafficClientErrorMessages.FromException(ex), stale = true });
                }
                catch
                {
                    /* ignore */
                }
            }
        });
    }

    /// <summary>
    /// Narrow live polling to selected interfaces (uses monitor-traffic) or all interfaces.
    /// Pass <paramref name="includeDynamicPppoe"/> to include subscriber PPPoE sessions in an «all» snapshot.
    /// </summary>
    public Task SetTrafficFocus(
        int networkId,
        int mikrotikServerId,
        bool allInterfaces,
        string[]? interfaceNames,
        bool includeDynamicPppoe = false)
    {
        _coordinator.SetFocus(
            Context.ConnectionId,
            (networkId, mikrotikServerId),
            allInterfaces,
            interfaceNames,
            includeDynamicPppoe);
        return Task.CompletedTask;
    }

    public async Task LeaveTraffic(int networkId, int mikrotikServerId)
    {
        string group = GroupName(networkId, mikrotikServerId);
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, group);
        _coordinator.UnregisterClient(Context.ConnectionId, (networkId, mikrotikServerId));
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        _coordinator.UnregisterAllForConnection(Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }
}
