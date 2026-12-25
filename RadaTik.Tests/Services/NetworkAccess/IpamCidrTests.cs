using RadaTik.Services.NetworkAccess;
using Xunit;

namespace RadaTik.Tests.Services.NetworkAccess;

public sealed class IpamCidrTests
{
    [Fact]
    public void TryNormalize_AcceptsIpv4AndMasksHostBits()
    {
        Assert.True(IpamCidr.TryNormalize("10.10.0.20/24", out string normalized, out _));
        Assert.Equal("10.10.0.0/24", normalized);
    }

    [Fact]
    public void NextFree_SkipsNetworkBroadcastGatewayAndUsedAddresses()
    {
        string? next = IpamCidr.NextFree(
            "10.10.0.0/29",
            ["10.10.0.2"],
            "10.10.0.1");

        Assert.Equal("10.10.0.3", next);
        Assert.False(IpamCidr.IsUsableHost("10.10.0.0/29", "10.10.0.0"));
        Assert.False(IpamCidr.IsUsableHost("10.10.0.0/29", "10.10.0.7"));
    }
}
