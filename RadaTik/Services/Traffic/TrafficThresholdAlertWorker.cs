using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;

namespace RadaTik.Services.Traffic;

/// <summary>
/// Raises in-app notifications when server or interface sustained averages exceed configured warn thresholds.
/// </summary>
public sealed class TrafficThresholdAlertWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<TrafficThresholdAlertWorker> _logger;
    private readonly IOptionsMonitor<TrafficAlertOptions> _options;

    public TrafficThresholdAlertWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<TrafficThresholdAlertWorker> logger,
        IOptionsMonitor<TrafficAlertOptions> options)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _options = options;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            TrafficAlertOptions opts = _options.CurrentValue;
            int minutes = Math.Clamp(opts.AlertCheckIntervalMinutes <= 0 ? 2 : opts.AlertCheckIntervalMinutes, 1, 30);
            using var timer = new PeriodicTimer(TimeSpan.FromMinutes(minutes));

            try
            {
                await timer.WaitForNextTickAsync(stoppingToken);
                await CheckAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Traffic threshold alert cycle failed.");
            }
        }
    }

    private async Task CheckAsync(CancellationToken ct)
    {
        using IServiceScope scope = _scopeFactory.CreateScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        TrafficAlertThresholdPolicy policy = scope.ServiceProvider.GetRequiredService<TrafficAlertThresholdPolicy>();

        TrafficAlertOptions opts = _options.CurrentValue;
        TimeSpan sustain = TimeSpan.FromMinutes(Math.Clamp(
            opts.AlertSustainMinutes <= 0 ? 5 : opts.AlertSustainMinutes, 2, 60));
        TimeSpan ifaceSampleInterval = TimeSpan.FromMinutes(Math.Clamp(
            opts.InterfaceStatsSampleIntervalMinutes <= 0 ? 5 : opts.InterfaceStatsSampleIntervalMinutes, 1, 60));
        TimeSpan ifaceSustain = TrafficAlertEvaluator.ResolveSustainWindow(
            sustain, ifaceSampleInterval, TrafficAlertEvaluator.InterfaceMinSamples);

        DateTime utcNow = DateTime.UtcNow;
        DateTime serverFrom = utcNow - sustain;
        DateTime ifaceFrom = utcNow - ifaceSustain;
        string hourBucket = utcNow.ToString("yyyyMMddHH");

        List<MikroTikServer> servers = await db.MikroTikServers.AsNoTracking()
            .Where(s => s.IsActive && s.NetworkId.HasValue)
            .Select(s => new MikroTikServer
            {
                Id = s.Id,
                Name = s.Name,
                NetworkId = s.NetworkId,
                TrafficAlertEnabled = s.TrafficAlertEnabled,
                TrafficAlertRxWarnMbps = s.TrafficAlertRxWarnMbps,
                TrafficAlertTxWarnMbps = s.TrafficAlertTxWarnMbps,
            })
            .ToListAsync(ct);

        if (servers.Count == 0)
        {
            return;
        }

        List<int> serverIds = servers.Select(s => s.Id).ToList();

        var serverSampleRows = await db.MikroTikServerTrafficSamples.AsNoTracking()
            .Where(s => serverIds.Contains(s.MikroTikServerId) && s.CapturedAtUtc >= serverFrom)
            .Select(s => new { s.MikroTikServerId, s.RxBps, s.TxBps })
            .ToListAsync(ct);

        Dictionary<int, List<(double RxBps, double TxBps)>> samplesByServer = serverSampleRows
            .GroupBy(s => s.MikroTikServerId)
            .ToDictionary(g => g.Key, g => g.Select(x => (x.RxBps, x.TxBps)).ToList());

        List<MikroTikInterfaceCatalogEntry> alertIfaces = await db.MikroTikInterfaceCatalogEntries.AsNoTracking()
            .Where(e => serverIds.Contains(e.MikroTikServerId) && e.TrafficAlertEnabled)
            .Select(e => new MikroTikInterfaceCatalogEntry
            {
                Id = e.Id,
                MikroTikServerId = e.MikroTikServerId,
                NetworkId = e.NetworkId,
                InterfaceName = e.InterfaceName,
                TrafficAlertEnabled = e.TrafficAlertEnabled,
                TrafficAlertRxWarnMbps = e.TrafficAlertRxWarnMbps,
                TrafficAlertTxWarnMbps = e.TrafficAlertTxWarnMbps,
            })
            .ToListAsync(ct);

        Dictionary<string, List<(double RxBps, double TxBps)>> ifaceSampleMap =
            new(StringComparer.OrdinalIgnoreCase);

        if (alertIfaces.Count > 0)
        {
            List<int> ifaceServerIds = alertIfaces.Select(i => i.MikroTikServerId).Distinct().ToList();
            HashSet<string> ifaceNames = alertIfaces
                .Select(i => i.InterfaceName)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var ifaceSampleRows = await db.MikroTikInterfaceTrafficSamples.AsNoTracking()
                .Where(s => ifaceServerIds.Contains(s.MikroTikServerId)
                            && s.CapturedAtUtc >= ifaceFrom
                            && ifaceNames.Contains(s.InterfaceName))
                .Select(s => new { s.MikroTikServerId, s.InterfaceName, s.RxBps, s.TxBps })
                .ToListAsync(ct);

            ifaceSampleMap = ifaceSampleRows
                .GroupBy(s => InterfaceSampleKey(s.MikroTikServerId, s.InterfaceName), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(x => (x.RxBps, x.TxBps)).ToList(),
                    StringComparer.OrdinalIgnoreCase);
        }

        Dictionary<int, List<string>> adminCache = new();
        List<TrafficAlertBreach> breaches = new();

        foreach (MikroTikServer server in servers)
        {
            int networkId = server.NetworkId!.Value;

            if (policy.TryResolveServer(server, out TrafficAlertThresholds serverThresholds)
                && samplesByServer.TryGetValue(server.Id, out List<(double RxBps, double TxBps)>? sSamples)
                && TrafficAlertEvaluator.TryEvaluate(
                    sSamples,
                    serverThresholds,
                    TrafficAlertEvaluator.ServerMinSamples,
                    out bool sRx,
                    out bool sTx,
                    out double sAvgRx,
                    out double sAvgTx))
            {
                breaches.Add(new TrafficAlertBreach(
                    TrafficAlertScope.Server,
                    server.Id,
                    server.Name,
                    networkId,
                    InterfaceName: null,
                    sRx,
                    sTx,
                    sAvgRx,
                    sAvgTx,
                    serverThresholds.RxWarnBps,
                    serverThresholds.TxWarnBps,
                    sustain));
            }

            foreach (MikroTikInterfaceCatalogEntry iface in alertIfaces.Where(i => i.MikroTikServerId == server.Id))
            {
                if (!policy.TryResolveInterface(iface, server, out TrafficAlertThresholds ifaceThresholds))
                {
                    continue;
                }

                string mapKey = InterfaceSampleKey(server.Id, iface.InterfaceName);
                if (!ifaceSampleMap.TryGetValue(mapKey, out List<(double RxBps, double TxBps)>? iSamples))
                {
                    continue;
                }

                if (!TrafficAlertEvaluator.TryEvaluate(
                        iSamples,
                        ifaceThresholds,
                        TrafficAlertEvaluator.InterfaceMinSamples,
                        out bool iRx,
                        out bool iTx,
                        out double iAvgRx,
                        out double iAvgTx))
                {
                    continue;
                }

                breaches.Add(new TrafficAlertBreach(
                    TrafficAlertScope.Interface,
                    server.Id,
                    server.Name,
                    networkId,
                    iface.InterfaceName,
                    iRx,
                    iTx,
                    iAvgRx,
                    iAvgTx,
                    ifaceThresholds.RxWarnBps,
                    ifaceThresholds.TxWarnBps,
                    ifaceSustain));
            }
        }

        foreach (TrafficAlertBreach breach in breaches)
        {
            string dedupePrefix = TrafficAlertEvaluator.BuildDedupeKeyPrefix(
                breach.ServerId, hourBucket, breach.Scope, breach.InterfaceName);

            if (await db.UserNotifications.AsNoTracking().AnyAsync(n => n.Key.StartsWith(dedupePrefix), ct))
            {
                continue;
            }

            if (!adminCache.TryGetValue(breach.NetworkId, out List<string>? adminIds))
            {
                adminIds = await ResolveRecipientUserIdsAsync(db, breach.NetworkId, ct);
                adminCache[breach.NetworkId] = adminIds;
            }

            if (adminIds.Count == 0)
            {
                _logger.LogWarning(
                    "Traffic threshold breach on server {ServerId} network {NetworkId} had no NetworkAdministrator recipients.",
                    breach.ServerId,
                    breach.NetworkId);
                continue;
            }

            string title = TrafficAlertEvaluator.Clip(
                breach.Scope == TrafficAlertScope.Interface
                    ? $"تنبيه ترافك — {breach.ServerName} / {breach.InterfaceName}"
                    : $"تنبيه ترافك — {breach.ServerName}",
                200);

            string msg = TrafficAlertEvaluator.Clip(
                ($"متوسط الترافك خلال {breach.SustainWindow.TotalMinutes:0} دقائق تجاوز العتبة: " +
                 (breach.RxExceeded ? $"RX≈{breach.AvgRxBps / 1e6:0.##} Mbps (حد {breach.RxWarnBps / 1e6:0.##}) " : "") +
                 (breach.TxExceeded ? $"TX≈{breach.AvgTxBps / 1e6:0.##} Mbps (حد {breach.TxWarnBps / 1e6:0.##})" : "")).Trim(),
                1000);

            foreach (string uid in adminIds)
            {
                db.UserNotifications.Add(new UserNotification
                {
                    Key = TrafficAlertEvaluator.BuildNotificationKey(
                        dedupePrefix, breach.RxExceeded, breach.TxExceeded, uid),
                    UserId = uid,
                    NetworkId = breach.NetworkId,
                    Type = NotificationType.TrafficThresholdExceeded,
                    Title = title,
                    Message = msg,
                    CreatedAt = DateTime.UtcNow,
                });
            }

            try
            {
                await db.SaveChangesAsync(ct);
                _logger.LogInformation(
                    "Traffic threshold notification created for server {ServerId} scope {Scope} iface {Iface} recipients {Count}",
                    breach.ServerId,
                    breach.Scope,
                    breach.InterfaceName ?? "-",
                    adminIds.Count);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "Failed to persist traffic threshold notification for server {ServerId} scope {Scope}",
                    breach.ServerId,
                    breach.Scope);
                foreach (var entry in db.ChangeTracker.Entries<UserNotification>().Where(e => e.State == EntityState.Added))
                {
                    entry.State = EntityState.Detached;
                }
            }
        }
    }

    /// <summary>
    /// Company admins often live on the parent network while MikroTik servers sit on a child.
    /// Match Receiver/ERP notification scope: parent + children + ManagerUserId.
    /// </summary>
    private static async Task<List<string>> ResolveRecipientUserIdsAsync(
        ApplicationDbContext db,
        int networkId,
        CancellationToken ct)
    {
        HashSet<string> recipients = new(StringComparer.OrdinalIgnoreCase);
        List<int> companyScope = await PricingChargeHelper.GetCompanyScopeNetworkIdsForSelectedAsync(db, networkId, ct);

        string? managerUserId = await db.Networks.AsNoTracking()
            .Where(n => companyScope.Contains(n.Id) && n.ManagerUserId != null && n.ManagerUserId != "")
            .OrderBy(n => n.ParentNetworkId.HasValue ? 1 : 0)
            .Select(n => n.ManagerUserId)
            .FirstOrDefaultAsync(ct);
        if (!string.IsNullOrWhiteSpace(managerUserId))
        {
            recipients.Add(managerUserId);
        }

        List<string> roleUserIds = await (
            from u in db.Users.AsNoTracking()
            join ur in db.UserRoles.AsNoTracking() on u.Id equals ur.UserId
            join r in db.Roles.AsNoTracking() on ur.RoleId equals r.Id
            where u.NetworkId.HasValue
                  && companyScope.Contains(u.NetworkId.Value)
                  && r.Name == RoleNames.NetworkAdministrator
            select u.Id
        ).Distinct().ToListAsync(ct);

        foreach (string uid in roleUserIds)
        {
            recipients.Add(uid);
        }

        return recipients.ToList();
    }

    private static string InterfaceSampleKey(int serverId, string interfaceName)
        => $"{serverId}\u001f{interfaceName}";
}
