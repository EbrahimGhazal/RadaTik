using Microsoft.Extensions.Options;
using RadaTik.Models;
using RadaTik.Services.Traffic;
using Xunit;

namespace RadaTik.Tests.Services.Traffic;

public sealed class TrafficAlertThresholdPolicyTests
{
    [Fact]
    public void TryResolveServer_UsesPlatformDefaultsWhenServerThresholdsNull()
    {
        TrafficAlertThresholdPolicy policy = CreatePolicy(rx: 150, tx: 100);
        var server = new MikroTikServer { TrafficAlertEnabled = true };

        Assert.True(policy.TryResolveServer(server, out TrafficAlertThresholds thresholds));
        Assert.Equal(150d * 1_000_000d, thresholds.RxWarnBps);
        Assert.Equal(100d * 1_000_000d, thresholds.TxWarnBps);
    }

    [Fact]
    public void TryResolveServer_UsesServerOverrides()
    {
        TrafficAlertThresholdPolicy policy = CreatePolicy();
        var server = new MikroTikServer
        {
            TrafficAlertEnabled = true,
            TrafficAlertRxWarnMbps = 80,
            TrafficAlertTxWarnMbps = 40,
        };

        Assert.True(policy.TryResolveServer(server, out TrafficAlertThresholds thresholds));
        Assert.Equal(80d * 1_000_000d, thresholds.RxWarnBps);
        Assert.Equal(40d * 1_000_000d, thresholds.TxWarnBps);
    }

    [Fact]
    public void TryResolveServer_ReturnsFalseWhenDisabled()
    {
        TrafficAlertThresholdPolicy policy = CreatePolicy();
        var server = new MikroTikServer
        {
            TrafficAlertEnabled = false,
            TrafficAlertRxWarnMbps = 10,
        };

        Assert.False(policy.TryResolveServer(server, out _));
    }

    [Fact]
    public void TryResolveInterface_InheritsServerThenPlatform()
    {
        TrafficAlertThresholdPolicy policy = CreatePolicy(rx: 150, tx: 100);
        var server = new MikroTikServer
        {
            TrafficAlertEnabled = true,
            TrafficAlertRxWarnMbps = 90,
            TrafficAlertTxWarnMbps = null,
        };
        var iface = new MikroTikInterfaceCatalogEntry
        {
            TrafficAlertEnabled = true,
            TrafficAlertRxWarnMbps = null,
            TrafficAlertTxWarnMbps = 25,
        };

        Assert.True(policy.TryResolveInterface(iface, server, out TrafficAlertThresholds thresholds));
        Assert.Equal(90d * 1_000_000d, thresholds.RxWarnBps);
        Assert.Equal(25d * 1_000_000d, thresholds.TxWarnBps);
    }

    [Fact]
    public void TryResolveInterface_ReturnsFalseWhenNotOptedIn()
    {
        TrafficAlertThresholdPolicy policy = CreatePolicy();
        var server = new MikroTikServer { TrafficAlertEnabled = true };
        var iface = new MikroTikInterfaceCatalogEntry
        {
            TrafficAlertEnabled = false,
            TrafficAlertRxWarnMbps = 5,
        };

        Assert.False(policy.TryResolveInterface(iface, server, out _));
    }

    private static TrafficAlertThresholdPolicy CreatePolicy(double rx = 150, double tx = 100)
    {
        var options = Options.Create(new TrafficAlertOptions
        {
            KpiThresholds = new TrafficKpiThresholdOptions
            {
                PeakRxWarnMbps = rx,
                PeakTxWarnMbps = tx,
            }
        });
        return new TrafficAlertThresholdPolicy(new StaticOptionsMonitor(options.Value));
    }

    private sealed class StaticOptionsMonitor : IOptionsMonitor<TrafficAlertOptions>
    {
        public StaticOptionsMonitor(TrafficAlertOptions current) => CurrentValue = current;

        public TrafficAlertOptions CurrentValue { get; }

        public TrafficAlertOptions Get(string? name) => CurrentValue;

        public IDisposable OnChange(Action<TrafficAlertOptions, string?> listener) => NullDisposable.Instance;

        private sealed class NullDisposable : IDisposable
        {
            public static readonly NullDisposable Instance = new();
            public void Dispose() { }
        }
    }
}
