using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RadaTik.Data;
using RadaTik.Dtos.Traffic;
using RadaTik.Models;

namespace RadaTik.Services.Traffic;

/// <summary>
/// Samples per-server and per-interface RX/TX rates periodically and stores them for historical analytics.
/// Runs servers in parallel (bounded) and skips hosts whose circuit breaker is open.
/// </summary>
public sealed class TrafficStatisticsSamplerWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ITrafficServerCircuitBreaker _circuitBreaker;
    private readonly IOptionsMonitor<TrafficMonitoringOptions> _options;
    private readonly ILogger<TrafficStatisticsSamplerWorker> _logger;
    private DateTime _lastInterfaceSampleUtc = DateTime.MinValue;

    public TrafficStatisticsSamplerWorker(
        IServiceScopeFactory scopeFactory,
        ITrafficServerCircuitBreaker circuitBreaker,
        IOptionsMonitor<TrafficMonitoringOptions> options,
        ILogger<TrafficStatisticsSamplerWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _circuitBreaker = circuitBreaker;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        TrafficMonitoringOptions startup = _options.CurrentValue;
        _logger.LogInformation(
            "Traffic statistics sampler started. ServerInterval={Interval}m, InterfaceInterval={IfaceInterval}m, MaxParallel={MaxParallel}",
            Math.Clamp(startup.StatsSampleIntervalMinutes <= 0 ? 1 : startup.StatsSampleIntervalMinutes, 1, 60),
            Math.Clamp(startup.InterfaceStatsSampleIntervalMinutes <= 0 ? 5 : startup.InterfaceStatsSampleIntervalMinutes, 1, 60),
            Math.Clamp(startup.SamplerMaxParallel <= 0 ? 6 : startup.SamplerMaxParallel, 1, 32));

        while (!stoppingToken.IsCancellationRequested)
        {
            TrafficMonitoringOptions opts = _options.CurrentValue;
            int sampleMinutes = Math.Clamp(opts.StatsSampleIntervalMinutes <= 0 ? 1 : opts.StatsSampleIntervalMinutes, 1, 60);
            try
            {
                await Task.Delay(TimeSpan.FromMinutes(sampleMinutes), stoppingToken);
                await SampleAndPersistAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Traffic statistics sampling cycle failed.");
            }
        }
    }

    private async Task SampleAndPersistAsync(CancellationToken cancellationToken)
    {
        using var listScope = _scopeFactory.CreateScope();
        var listDb = listScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        TrafficMonitoringOptions opts = _options.CurrentValue;
        int ifaceMinutes = Math.Clamp(
            opts.InterfaceStatsSampleIntervalMinutes <= 0 ? 5 : opts.InterfaceStatsSampleIntervalMinutes,
            1,
            60);
        int maxParallel = Math.Clamp(opts.SamplerMaxParallel <= 0 ? 6 : opts.SamplerMaxParallel, 1, 32);
        DateTime utcNow = DateTime.UtcNow;
        bool persistInterfaces = utcNow - _lastInterfaceSampleUtc >= TimeSpan.FromMinutes(ifaceMinutes);

        List<MikroTikServer> servers = await listDb.MikroTikServers.AsNoTracking()
            .Where(s => s.IsActive && s.NetworkId.HasValue)
            .Select(s => new MikroTikServer
            {
                Id = s.Id,
                Name = s.Name,
                Host = s.Host,
                Port = s.Port,
                User = s.User,
                Pass = s.Pass,
                NetworkId = s.NetworkId,
                IsActive = s.IsActive,
            })
            .ToListAsync(cancellationToken);

        if (servers.Count == 0)
        {
            return;
        }

        var serverSamples = new System.Collections.Concurrent.ConcurrentBag<MikroTikServerTrafficSample>();
        var ifaceSamples = persistInterfaces
            ? new System.Collections.Concurrent.ConcurrentBag<MikroTikInterfaceTrafficSample>()
            : null;

        using var gate = new SemaphoreSlim(maxParallel, maxParallel);
        Task[] tasks = servers.Select(async server =>
        {
            await gate.WaitAsync(cancellationToken);
            try
            {
                await SampleOneServerAsync(server, utcNow, ifaceSamples, serverSamples, cancellationToken);
            }
            finally
            {
                gate.Release();
            }
        }).ToArray();

        await Task.WhenAll(tasks);

        if (serverSamples.IsEmpty && (ifaceSamples == null || ifaceSamples.IsEmpty))
        {
            return;
        }

        using var persistScope = _scopeFactory.CreateScope();
        ApplicationDbContext db = persistScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        if (!serverSamples.IsEmpty)
        {
            db.MikroTikServerTrafficSamples.AddRange(serverSamples);
        }

        if (ifaceSamples is { IsEmpty: false })
        {
            db.MikroTikInterfaceTrafficSamples.AddRange(ifaceSamples);
            _lastInterfaceSampleUtc = utcNow;
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task SampleOneServerAsync(
        MikroTikServer server,
        DateTime utcNow,
        System.Collections.Concurrent.ConcurrentBag<MikroTikInterfaceTrafficSample>? ifaceSamples,
        System.Collections.Concurrent.ConcurrentBag<MikroTikServerTrafficSample> serverSamples,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (server.NetworkId is not int networkId)
        {
            return;
        }

        if (_circuitBreaker.IsOpen(server.Id))
        {
            _logger.LogDebug("Skipping stats sample for server {ServerId}: circuit open", server.Id);
            return;
        }

        try
        {
            using IServiceScope scope = _scopeFactory.CreateScope();
            MikroTikTrafficSnapshotReader reader =
                scope.ServiceProvider.GetRequiredService<MikroTikTrafficSnapshotReader>();
            ITrafficInterfaceCatalogStore catalogStore =
                scope.ServiceProvider.GetRequiredService<ITrafficInterfaceCatalogStore>();

            // Exclude dynamic PPPoE — otherwise sampling a busy concentrator takes minutes
            // and fills history with hundreds of idle zero-rate rows.
            var snapshot = reader.BuildSnapshot(
                server,
                networkId,
                streamKey: "stats",
                includeDynamicPppoe: false);

            ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            List<string> alertNameList = await db.MikroTikInterfaceCatalogEntries.AsNoTracking()
                .Where(e => e.MikroTikServerId == server.Id && e.TrafficAlertEnabled)
                .Select(e => e.InterfaceName)
                .ToListAsync(cancellationToken);
            HashSet<string> alertNames = alertNameList.ToHashSet(StringComparer.OrdinalIgnoreCase);

            TrafficMonitoringOptions opts = _options.CurrentValue;
            int maxIfaces = Math.Clamp(
                opts.InterfaceSampleMaxPerServer <= 0
                    ? TrafficImportantInterfaceSelector.DefaultMaxPerServer
                    : opts.InterfaceSampleMaxPerServer,
                1,
                32);

            IReadOnlyList<InterfaceTrafficLineDto> important = TrafficImportantInterfaceSelector.Select(
                snapshot.Interfaces,
                alertNames,
                maxIfaces);
            (double rxBps, double txBps, int ifaceCount) =
                TrafficImportantInterfaceSelector.ResolveServerTotals(snapshot.Interfaces, important);

            serverSamples.Add(new MikroTikServerTrafficSample
            {
                NetworkId = networkId,
                MikroTikServerId = server.Id,
                CapturedAtUtc = utcNow,
                InterfaceCount = ifaceCount,
                RxBps = rxBps,
                TxBps = txBps,
            });

            try
            {
                await catalogStore.UpsertAsync(
                    networkId,
                    server.Id,
                    server.Name ?? $"Server #{server.Id}",
                    snapshot.Interfaces,
                    cancellationToken);
            }
            catch (Exception catalogEx)
            {
                _logger.LogDebug(catalogEx, "Catalog persist failed for server {ServerId}", server.Id);
            }

            // Skip first-tracker cycle (all rates 0) so history is not polluted with zeros.
            bool hasMeaningfulRates = important.Any(i => i.RxBps > 0 || i.TxBps > 0);

            if (ifaceSamples != null && hasMeaningfulRates)
            {
                foreach (var iface in important)
                {
                    ifaceSamples.Add(new MikroTikInterfaceTrafficSample
                    {
                        NetworkId = networkId,
                        MikroTikServerId = server.Id,
                        InterfaceName = iface.Name.Length > 128 ? iface.Name[..128] : iface.Name,
                        CapturedAtUtc = utcNow,
                        RxBps = Math.Max(0d, iface.RxBps),
                        TxBps = Math.Max(0d, iface.TxBps),
                    });
                }
            }

            _circuitBreaker.RecordSuccess(server.Id);
        }
        catch (Exception ex)
        {
            _circuitBreaker.RecordFailure(server.Id);
            _logger.LogDebug(
                ex,
                "Traffic statistics sample failed for server {ServerId} ({Host})",
                server.Id,
                server.Host);
        }
    }
}
