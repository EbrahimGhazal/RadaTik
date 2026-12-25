using RadaTik.Security;
using RadaTik.Services.Auth;
using Xunit;

namespace RadaTik.Tests.Services.Auth;

public class PasswordResetRoutingPolicyTests
{
    private readonly PasswordResetRoutingPolicy _policy = new();

    [Theory]
    [InlineData(RoleNames.CompanyEmployee)]
    [InlineData(RoleNames.EmployeeLegacy)]
    [InlineData(RoleNames.Client)]
    public void EmployeeOrClient_RoutesToCompanyAdmin(string role)
    {
        PasswordResetEligibility result = _policy.Evaluate([role]);
        Assert.True(result.CanRequest);
        Assert.True(result.ForceAdminRequest);
        Assert.Equal(PasswordResetAudience.CompanyAdmin, result.AdminAudience);
        Assert.Contains("مدير الشركة", result.AdminConfirmationMessage);
    }

    [Theory]
    [InlineData(RoleNames.NetworkAdministrator)]
    [InlineData(RoleNames.CollectionPoint)]
    [InlineData(RoleNames.SystemEmployee)]
    public void CompanyManagerOrCollection_RoutesToSystemAdmin(string role)
    {
        PasswordResetEligibility result = _policy.Evaluate([role]);
        Assert.True(result.CanRequest);
        Assert.True(result.ForceAdminRequest);
        Assert.Equal(PasswordResetAudience.SystemAdmin, result.AdminAudience);
        Assert.Contains("مدير النظام", result.AdminConfirmationMessage);
    }

    [Fact]
    public void MixedCompanyManagerAndEmployee_EscalatesToSystemAdmin()
    {
        PasswordResetEligibility result = _policy.Evaluate(
        [
            RoleNames.NetworkAdministrator,
            RoleNames.CompanyEmployee
        ]);

        Assert.Equal(PasswordResetAudience.SystemAdmin, result.AdminAudience);
    }

    [Fact]
    public void UnknownRole_CannotRequest()
    {
        PasswordResetEligibility result = _policy.Evaluate(["SomeOtherRole"]);
        Assert.False(result.CanRequest);
    }
}
