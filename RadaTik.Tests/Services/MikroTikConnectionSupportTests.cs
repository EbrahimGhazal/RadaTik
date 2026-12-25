using System.Net.Sockets;
using RadaTik.Services.MikroTik;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class MikroTikConnectionSupportTests
{
    [Fact]
    public void IsHardConnectFailure_DetectsSocketTimeout()
    {
        Exception ex = new InvalidOperationException(
            "wrap",
            new SocketException((int)SocketError.TimedOut));

        Assert.True(MikroTikConnectionSupport.IsHardConnectFailure(ex));
    }

    [Fact]
    public void TryReachTcp_ReturnsFalseForUnreachablePort()
    {
        Assert.False(MikroTikConnectionSupport.TryReachTcp("127.0.0.1", 1, timeoutMs: 400));
    }

    [Fact]
    public void ResolveConnectionType_UsesApiSslWhenEnabledOrPort8729()
    {
        Assert.Equal(
            tik4net.TikConnectionType.Api,
            MikroTikConnectionSupport.ResolveConnectionType(new RadaTik.Models.MikroTikServer { Port = 8728 }));
        Assert.Equal(
            tik4net.TikConnectionType.ApiSsl,
            MikroTikConnectionSupport.ResolveConnectionType(new RadaTik.Models.MikroTikServer { Port = 8728, UseApiSsl = true }));
        Assert.Equal(
            tik4net.TikConnectionType.ApiSsl,
            MikroTikConnectionSupport.ResolveConnectionType(new RadaTik.Models.MikroTikServer { Port = 8729 }));
    }

    [Fact]
    public void IsHardConnectFailure_IgnoresUnrelatedErrors()
    {
        Exception ex = new InvalidOperationException("profile missing on device");
        Assert.False(MikroTikConnectionSupport.IsHardConnectFailure(ex));
    }

    [Fact]
    public void InteractiveEditConnect_AllowsLongerRouterTimeoutThanBackgroundReads()
    {
        Assert.True(MikroTikConnectionSupport.InteractiveConnectTimeoutMs > MikroTikConnectionSupport.QuickConnectTimeoutMs);
        Assert.True(MikroTikConnectionSupport.InteractiveConnectRetries > MikroTikConnectionSupport.DefaultConnectRetries);
    }
}
