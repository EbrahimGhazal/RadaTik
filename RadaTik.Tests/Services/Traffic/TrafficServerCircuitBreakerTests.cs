using Microsoft.Extensions.Options;
using RadaTik.Services.Traffic;
using Xunit;

namespace RadaTik.Tests.Services.Traffic;

public sealed class TrafficServerCircuitBreakerTests
{
    [Fact]
    public void Opens_After_Configured_Failures_And_Closes_After_CooldownDown()
    {
        TrafficMonitoringOptions opts = new()
        {
            CircuitFailureThreshold = 2,
            CircuitOpenSeconds = 1,
        };
        TrafficServerCircuitBreaker sut = new(new StaticOptionsMonitor(opts));

        Assert.False(sut.IsOpen(9));
        sut.RecordFailure(9);
        Assert.False(sut.IsOpen(9));
        sut.RecordFailure(9);
        Assert.True(sut.IsOpen(9));
        Assert.NotNull(sut.GetClientMessage(9));

        Thread.Sleep(1100);
        Assert.False(sut.IsOpen(9)); // half-open probe allowed
        sut.RecordSuccess(9);
        Assert.False(sut.IsOpen(9));
        Assert.Null(sut.GetClientMessage(9));
    }

    [Fact]
    public void Success_Resets_Failure_Count()
    {
        TrafficMonitoringOptions opts = new()
        {
            CircuitFailureThreshold = 3,
            CircuitOpenSeconds = 60,
        };
        TrafficServerCircuitBreaker sut = new(new StaticOptionsMonitor(opts));

        sut.RecordFailure(1);
        sut.RecordFailure(1);
        sut.RecordSuccess(1);
        sut.RecordFailure(1);
        Assert.False(sut.IsOpen(1));
    }

    private sealed class StaticOptionsMonitor(TrafficMonitoringOptions current)
        : IOptionsMonitor<TrafficMonitoringOptions>
    {
        public TrafficMonitoringOptions CurrentValue { get; } = current;

        public TrafficMonitoringOptions Get(string? name) => CurrentValue;

        public IDisposable? OnChange(Action<TrafficMonitoringOptions, string?> listener) => null;
    }
}
