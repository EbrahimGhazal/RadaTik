using Microsoft.AspNetCore.Identity;
using Moq;
using RadaTik.Models;
using RadaTik.Security;
using Xunit;

namespace RadaTik.Tests.Security;

public sealed class ClientPasswordValidatorTests
{
    [Fact]
    public async Task ValidateAsync_RejectsEmptyClientPassword()
    {
        ClientPasswordValidator validator = new();
        ApplicationUser user = new() { ClientId = 7 };

        IdentityResult result = await validator.ValidateAsync(CreateManager(), user, " ");

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task ValidateAsync_AcceptsShortClientPassword()
    {
        ClientPasswordValidator validator = new();
        ApplicationUser user = new() { ClientId = 7 };

        IdentityResult result = await validator.ValidateAsync(CreateManager(), user, "test");

        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task ValidateAsync_SkipsNonClientAccounts()
    {
        ClientPasswordValidator validator = new();
        ApplicationUser user = new();

        IdentityResult result = await validator.ValidateAsync(CreateManager(), user, "x");

        Assert.True(result.Succeeded);
    }

    private static UserManager<ApplicationUser> CreateManager()
    {
        Mock<IUserStore<ApplicationUser>> store = new();
        return new Mock<UserManager<ApplicationUser>>(
            store.Object, null!, null!, null!, null!, null!, null!, null!, null!).Object;
    }
}
