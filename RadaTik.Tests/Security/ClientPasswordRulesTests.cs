using Microsoft.AspNetCore.Identity;
using RadaTik.Models;
using RadaTik.Security;
using Xunit;

namespace RadaTik.Tests.Security;

public class ClientPasswordRulesTests
{
    [Fact]
    public void ConfigureIdentityOptions_AllowsShortSubscriberAndMikroTikPasswords()
    {
        PasswordOptions options = new();

        ClientPasswordRules.ConfigureIdentityOptions(options);

        Assert.Equal(ClientPasswordRules.IdentitySyncMinimumLength, options.RequiredLength);
        Assert.Equal(1, options.RequiredLength);
        Assert.False(options.RequireDigit);
        Assert.False(options.RequireLowercase);
        Assert.False(options.RequireUppercase);
        Assert.False(options.RequireNonAlphanumeric);
    }

    [Fact]
    public void Validate_RequiresOnlyANonEmptySubscriberPassword()
    {
        Assert.Contains(
            ClientPasswordRules.Validate(" "),
            e => e.Contains("مطلوبة", StringComparison.Ordinal));

        Assert.Empty(ClientPasswordRules.Validate("test"));
    }

    [Fact]
    public void TryResolvePortalPassword_CopiesShortMikroTikPassword()
    {
        Assert.True(ClientPasswordRules.TryResolvePortalPassword(null, "short", out string copied, out _));
        Assert.Equal("short", copied);

        Assert.False(ClientPasswordRules.TryResolvePortalPassword(null, " ", out _, out string error));
        Assert.Equal("كلمة المرور مطلوبة.", error);
    }

    [Fact]
    public void StrongPasswordRules_StillProtectStaffAccounts()
    {
        Assert.Contains(
            StrongPasswordRules.Validate("short", "admin", "admin@radatik.local"),
            e => e.Contains("8", StringComparison.Ordinal));
        Assert.Empty(StrongPasswordRules.Validate("Admin@1234", "manager", "manager@radatik.local"));
    }

    [Fact]
    public void AccountPasswordPolicy_KeepsStaffStrongAndSubscribersSimple()
    {
        ApplicationUser staff = new() { UserName = "manager", Email = "manager@radatik.local" };
        ApplicationUser subscriber = new() { ClientId = 4, UserName = "sub" };

        Assert.NotEmpty(AccountPasswordPolicy.Validate(staff, "short"));
        Assert.Empty(AccountPasswordPolicy.Validate(staff, "Admin@1234"));
        Assert.Empty(AccountPasswordPolicy.Validate(subscriber, "test"));
        Assert.Contains(AccountPasswordPolicy.Validate(subscriber, " "), e => e.Contains("مطلوبة", StringComparison.Ordinal));
    }
}
