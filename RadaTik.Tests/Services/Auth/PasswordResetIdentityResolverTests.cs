using RadaTik.Security;
using RadaTik.Services.Auth;
using Xunit;

namespace RadaTik.Tests.Services.Auth;

public class PasswordResetIdentityResolverTests
{
    [Fact]
    public void ScoreRoles_PrefersCollectionPointOverClient()
    {
        int collectionScore = PasswordResetIdentityResolver.ScoreRoles([RoleNames.CollectionPoint]);
        int clientScore = PasswordResetIdentityResolver.ScoreRoles([RoleNames.Client]);
        Assert.True(collectionScore > clientScore);
    }

    [Fact]
    public void ScoreRoles_PrefersCompanyManagerOverEmployee()
    {
        int managerScore = PasswordResetIdentityResolver.ScoreRoles([RoleNames.NetworkAdministrator]);
        int employeeScore = PasswordResetIdentityResolver.ScoreRoles([RoleNames.CompanyEmployee]);
        Assert.True(managerScore > employeeScore);
    }
}
