using Microsoft.AspNetCore.Identity;
using RadaTik.Security;
using Xunit;

namespace RadaTik.Tests.Security;

public class ClientPasswordRulesTests
{
    [Fact]
    public void ConfigureIdentityOptions_RequiresEightCharacterPortalPasswords()
    {
        PasswordOptions options = new();

        ClientPasswordRules.ConfigureIdentityOptions(options);

        Assert.Equal(ClientPasswordRules.IdentitySyncMinimumLength, options.RequiredLength);
        Assert.Equal(8, options.RequiredLength);
        Assert.False(options.RequireDigit);
        Assert.False(options.RequireLowercase);
        Assert.False(options.RequireUppercase);
        Assert.False(options.RequireNonAlphanumeric);
    }

    [Fact]
    public void Validate_StillRequiresEightCharactersForPortalPasswordChange()
    {
        Assert.Contains(
            ClientPasswordRules.Validate("test"),
            e => e.Contains("8", StringComparison.Ordinal));

        Assert.Empty(ClientPasswordRules.Validate("test1234"));
    }

    [Fact]
    public void TryResolvePortalPassword_RejectsShortMikroTikFallback()
    {
        Assert.False(ClientPasswordRules.TryResolvePortalPassword(null, "short", out _, out string error));
        Assert.Equal(ClientPasswordRules.ShortMikroTikPortalMessage, error);

        Assert.True(ClientPasswordRules.TryResolvePortalPassword(null, "router88", out string copied, out _));
        Assert.Equal("router88", copied);

        Assert.True(ClientPasswordRules.TryResolvePortalPassword("portal88", "short", out string explicitPassword, out _));
        Assert.Equal("portal88", explicitPassword);
    }
}
