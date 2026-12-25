using System.Diagnostics;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RadaTik.Data;
using RadaTik.Hubs;
using RadaTik.Models;

namespace RadaTik.Services.Traffic;

/// <summary>
/// Polls MikroTik for active SignalR groups.
/// Default interval 1500ms; focused monitor-traffic watches can run faster (750ms).
/// Honors per-server circuit breaker and keeps the tick cadence stable after work.
/// </summary>
public sealed class TrafficBroadcastWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ITrafficMonitoringCoordinator _coordinator;
    private readonly ITrafficServerCircuitBreaker _circuitBreaker;
    private readonly IHubContext<TrafficHub> _hub;
    private readonly IOptionsMonitor<TrafficMonitoringOptions> _options;
    private readonly ILogger<TrafficBroadcastWorker> _logger;

    public TrafficBroadcastWorker(
        IServiceScopeFactory scopeFactory,
        ITrafficMonitoringCoordinator coordinator,
        ITrafficServerCircuitBreaker circuitBreaker,
        IHubContext<TrafficHub> hub,
        IOptionsMonitor<TrafficMonitoringOptions> options,
        ILogger<TrafficBroadcastWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _coordinator = coordinator;
        _circuitBreaker = circuitBreaker;
        _hub = hub;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            TrafficMonitoringOptions opts = _options.CurrentValue;
            int defaultMs = Math.Clamp(opts.PollIntervalMilliseconds <= 0 ? 1500 : opts.PollIntervalMilliseconds, 250, 60_000);
            int focusedMs = Math.Clamp(opts.FocusedPollIntervalMilliseconds <= 0 ? 750 : opts.FocusedPollIntervalMilliseconds, 250, 60_000);
            int maxParallel = Math.Clamp(opts.BroadcastMaxParallel <= 0 ? 6 : opts.BroadcastMaxParallel, 1, 32);

            var targets = _coordinator.GetActiveTargets();
            int delayMs = defaultMs;
            var sw = Stopwatch.StartNew();

            if (targets.Count > 0)
            {
                bool anyFocused = targets.Any(t =>
                {
                    TrafficServerFocus focus = _coordinator.GetFocusFor(t);
                    return !focus.AllInterfaces && focus.InterfaceNames.Count > 0;
                });
                if (anyFocused)
                {
                    delayMs = focusedMs;
                }

                using var gate = new SemaphoreSlim(maxParallel, maxParallel);
                Task[] tasks = targets.Select(async target =>
                {
                    await gate.WaitAsync(stoppingToken);
                    try
                    {
                        await BroadcastOneAsync(target.NetworkId, target.ServerId, stoppingToken);
                    }
                    finally
                    {
                        gate.Release();
                    }
                }).ToArray();
                await Task.WhenAll(tasks);
            }

            int remaining = delayMs - (int)sw.ElapsedMilliseconds;
            if (remaining < 50)
            {
                remaining = 50;
            }

            try
            {
                await Task.Delay(remaining, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task BroadcastOneAsync(int networkId, int serverId, CancellationToken ct)
    {
        if (_circuitBreaker.IsOpen(serverId))
        {
            string? msg = _circuitBreaker.GetClientMessage(serverId) ?? TrafficClientErrorMessages.CircuitOpen;
            try
            {
                string group = TrafficHub.GroupName(networkId, serverId);
                await _hub.Clients.Group(group).SendAsync(
                    TrafficHub.TrafficErrorMethod,
                    new { message = msg, stale = true },
                    ct);
            }
            catch (Exception sendEx)
            {
                _logger.LogDebug(sendEx, "Failed to push circuit-open traffic error");
            }

            return;
        }

        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var reader = scope.ServiceProvider.GetRequiredService<MikroTikTrafficSnapshotReader>();

            var server = await db.MikroTikServers.AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == serverId && s.NetworkId == networkId && s.IsActive, ct);

            if (server == null)
            {
                return;
            }

            var focus = _coordinator.GetFocusFor((networkId, serverId));
            var snapshot = reader.BuildFocusedSnapshot(server, networkId, focus);
            _circuitBreaker.RecordSuccess(serverId);
            var group = TrafficHub.GroupName(networkId, serverId);
            await _hub.Clients.Group(group).SendAsync(TrafficHub.TrafficUpdateMethod, snapshot, ct);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _circuitBreaker.RecordFailure(serverId);
            _logger.LogWarning(ex, "Traffic broadcast failed for network {NetworkId} server {ServerId}", networkId, serverId);
            try
            {
                var group = TrafficHub.GroupName(networkId, serverId);
                await _hub.Clients.Group(group).SendAsync(
                    TrafficHub.TrafficErrorMethod,
                    new { message = TrafficClientErrorMessages.FromException(ex), stale = true },
                    ct);
            }
            catch (Exception sendEx)
            {
                _logger.LogDebug(sendEx, "Failed to push traffic error to clients");
            }
        }
    }
}
