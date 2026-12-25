using RadaTik.Domain.Clients;
using Xunit;

namespace RadaTik.Tests.Domain;

public sealed class ClientProvisioningRulesTests
{
    [Theory]
    [InlineData(true, "مفعل")]
    [InlineData(false, "معطل")]
    public void ConnectionStatusFor_matches_legacy_literals(bool isActive, string expected) =>
        Assert.Equal(expected, ClientProvisioningRules.ConnectionStatusFor(isActive));

    [Theory]
    [InlineData(null, null)]
    [InlineData(0, null)]
    [InlineData(-1, null)]
    [InlineData(5, 5)]
    public void NormalizeReceiverId_clears_non_positive(int? input, int? expected) =>
        Assert.Equal(expected, ClientProvisioningRules.NormalizeReceiverId(input));

    [Fact]
    public void MikroTik_provision_and_cleanup_flags_are_stable()
    {
        Assert.False(ClientProvisioningRules.ShouldProvisionOnMikroTik(null));
        Assert.True(ClientProvisioningRules.ShouldProvisionOnMikroTik(1));
        Assert.False(ClientProvisioningRules.ShouldCleanupMikroTikOnFailure(false));
        Assert.True(ClientProvisioningRules.ShouldCleanupMikroTikOnFailure(true));
    }
}
