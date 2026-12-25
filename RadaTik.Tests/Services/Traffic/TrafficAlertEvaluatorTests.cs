using RadaTik.Services.Traffic;
using Xunit;

namespace RadaTik.Tests.Services.Traffic;

public sealed class TrafficAlertEvaluatorTests
{
    [Fact]
    public void TryEvaluate_DetectsSustainedRxBreach()
    {
        var samples = new List<(double, double)>
        {
            (200_000_000, 10_000_000),
            (210_000_000, 11_000_000),
            (190_000_000, 9_000_000),
        };
        var thresholds = new TrafficAlertThresholds(150_000_000, 100_000_000);

        Assert.True(TrafficAlertEvaluator.TryEvaluate(
            samples, thresholds, minSamples: 3,
            out bool rx, out bool tx, out double avgRx, out _));

        Assert.True(rx);
        Assert.False(tx);
        Assert.InRange(avgRx, 199_000_000, 201_000_000);
    }

    [Fact]
    public void TryEvaluate_RequiresMinimumSamples()
    {
        var samples = new List<(double, double)>
        {
            (500_000_000, 500_000_000),
            (500_000_000, 500_000_000),
        };
        var thresholds = new TrafficAlertThresholds(150_000_000, 100_000_000);

        Assert.False(TrafficAlertEvaluator.TryEvaluate(
            samples, thresholds, minSamples: 3,
            out _, out _, out _, out _));
    }

    [Fact]
    public void ResolveSustainWindow_ExpandsToCoverMinSamples()
    {
        TimeSpan configured = TimeSpan.FromMinutes(5);
        TimeSpan sampleInterval = TimeSpan.FromMinutes(5);

        TimeSpan window = TrafficAlertEvaluator.ResolveSustainWindow(configured, sampleInterval, minSamples: 2);

        Assert.Equal(TimeSpan.FromMinutes(10), window);
    }

    [Fact]
    public void BuildDedupeKeyPrefix_SeparatesServerAndInterfaceScopes()
    {
        string serverKey = TrafficAlertEvaluator.BuildDedupeKeyPrefix(7, "2026100712", TrafficAlertScope.Server, null);
        string ifaceKey = TrafficAlertEvaluator.BuildDedupeKeyPrefix(7, "2026100712", TrafficAlertScope.Interface, "ether1");

        Assert.Equal("traffic-thresh:7:2026100712:server:", serverKey);
        Assert.Equal("traffic-thresh:7:2026100712:iface:ether1:", ifaceKey);
        Assert.DoesNotContain(":server:", ifaceKey, StringComparison.Ordinal);
    }

    [Fact]
    public void SanitizeInterfaceToken_NeutralizesDelimiters()
    {
        Assert.Equal("bridge_local", TrafficAlertEvaluator.SanitizeInterfaceToken("bridge:local"));
    }

    [Fact]
    public void SanitizeInterfaceToken_TruncatesLongNamesWithStableSuffix()
    {
        string longName = new string('a', 80) + ":wan";
        string token = TrafficAlertEvaluator.SanitizeInterfaceToken(longName);

        Assert.True(token.Length <= TrafficAlertEvaluator.MaxInterfaceTokenLength);
        Assert.DoesNotContain(':', token);
        Assert.Equal(token, TrafficAlertEvaluator.SanitizeInterfaceToken(longName));
    }

    [Fact]
    public void BuildNotificationKey_StaysWithinMaxLengthForLongInterfaceAndUser()
    {
        string iface = new string('x', 120);
        string prefix = TrafficAlertEvaluator.BuildDedupeKeyPrefix(
            12345, "2026100712", TrafficAlertScope.Interface, iface);
        string userId = new string('u', 80);

        string key = TrafficAlertEvaluator.BuildNotificationKey(prefix, rxExceeded: true, txExceeded: true, userId);

        Assert.True(key.Length <= TrafficAlertEvaluator.NotificationKeyMaxLength);
        Assert.StartsWith("traffic-thresh:12345:2026100712:iface:", key, StringComparison.Ordinal);
    }
}
