using System.Collections.Concurrent;
using Microsoft.Extensions.Options;

namespace RadaTik.Services.Traffic;

public sealed class TrafficServerCircuitBreaker : ITrafficServerCircuitBreaker
{
    private readonly ConcurrentDictionary<int, CircuitState> _states = new();
    private readonly IOptionsMonitor<TrafficMonitoringOptions> _options;

    public TrafficServerCircuitBreaker(IOptionsMonitor<TrafficMonitoringOptions> options)
    {
        _options = options;
    }

    public bool IsOpen(int serverId)
    {
        if (!_states.TryGetValue(serverId, out CircuitState? state))
        {
            return false;
        }

        TrafficMonitoringOptions opts = _options.CurrentValue;
        int openSeconds = Math.Clamp(opts.CircuitOpenSeconds <= 0 ? 60 : opts.CircuitOpenSeconds, 1, 600);
        lock (state.Gate)
        {
            if (state.OpenedAtUtc is null)
            {
                return false;
            }

            if (DateTime.UtcNow - state.OpenedAtUtc.Value >= TimeSpan.FromSeconds(openSeconds))
            {
                // Half-open: allow one probe.
                state.OpenedAtUtc = null;
                state.HalfOpenProbePending = true;
                return false;
            }

            return true;
        }
    }

    public void RecordSuccess(int serverId)
    {
        CircuitState state = _states.GetOrAdd(serverId, static _ => new CircuitState());
        lock (state.Gate)
        {
            state.ConsecutiveFailures = 0;
            state.OpenedAtUtc = null;
            state.HalfOpenProbePending = false;
        }
    }

    public void RecordFailure(int serverId)
    {
        TrafficMonitoringOptions opts = _options.CurrentValue;
        int threshold = Math.Clamp(opts.CircuitFailureThreshold <= 0 ? 3 : opts.CircuitFailureThreshold, 1, 20);
        CircuitState state = _states.GetOrAdd(serverId, static _ => new CircuitState());
        lock (state.Gate)
        {
            state.ConsecutiveFailures++;
            state.HalfOpenProbePending = false;
            if (state.ConsecutiveFailures >= threshold)
            {
                state.OpenedAtUtc = DateTime.UtcNow;
            }
        }
    }

    public string? GetClientMessage(int serverId)
    {
        if (!_states.TryGetValue(serverId, out CircuitState? state))
        {
            return null;
        }

        TrafficMonitoringOptions opts = _options.CurrentValue;
        int openSeconds = Math.Clamp(opts.CircuitOpenSeconds <= 0 ? 60 : opts.CircuitOpenSeconds, 1, 600);
        lock (state.Gate)
        {
            if (state.OpenedAtUtc is null)
            {
                return null;
            }

            if (DateTime.UtcNow - state.OpenedAtUtc.Value >= TimeSpan.FromSeconds(openSeconds))
            {
                return null;
            }

            return TrafficClientErrorMessages.CircuitOpen;
        }
    }

    private sealed class CircuitState
    {
        public object Gate { get; } = new();
        public int ConsecutiveFailures { get; set; }
        public DateTime? OpenedAtUtc { get; set; }
        public bool HalfOpenProbePending { get; set; }
    }
}
