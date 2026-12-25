using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using Xunit;

namespace RadaTik.Tests.Helpers;

public sealed class CurrentUserDisplayNameTests
{
    [Fact]
    public async Task ResolveAsync_ForClient_PrefersLinkedClientNameOverAccountUserName()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Clients.Add(new Client
        {
            Id = 7,
            Name = "أحمد علي",
            UserName = "ahmad.acc",
            Password = "p",
            SID = "7",
            PhoneNumber = "0",
            IsActive = true
        });
        await db.SaveChangesAsync();

        ApplicationUser user = new()
        {
            Id = "u1",
            UserName = "ahmad.acc",
            FullName = "اسم الحساب",
            ClientId = 7
        };

        Mock<UserManager<ApplicationUser>> userManager = MockUserManager();
        userManager.Setup(m => m.GetUserAsync(It.IsAny<ClaimsPrincipal>())).ReturnsAsync(user);

        ClaimsPrincipal principal = new(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "ahmad.acc"),
            new Claim(ClaimTypes.Role, RoleNames.Client)
        ], "test"));

        (string display, string initials) = await CurrentUserDisplayName.ResolveAsync(
            userManager.Object,
            db,
            principal);

        Assert.Equal("أحمد علي", display);
        Assert.Equal("أ", initials);
    }

    [Fact]
    public async Task ResolveAsync_ForManager_PrefersFullName()
    {
        await using ApplicationDbContext db = CreateDb();
        ApplicationUser user = new()
        {
            Id = "u2",
            UserName = "RadaTik",
            FullName = "مدير الشبكة"
        };

        Mock<UserManager<ApplicationUser>> userManager = MockUserManager();
        userManager.Setup(m => m.GetUserAsync(It.IsAny<ClaimsPrincipal>())).ReturnsAsync(user);

        ClaimsPrincipal principal = new(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "RadaTik"),
            new Claim(ClaimTypes.Role, RoleNames.NetworkAdministrator)
        ], "test"));

        (string display, _) = await CurrentUserDisplayName.ResolveAsync(
            userManager.Object,
            db,
            principal);

        Assert.Equal("مدير الشبكة", display);
    }

    private static Mock<UserManager<ApplicationUser>> MockUserManager()
    {
        return new Mock<UserManager<ApplicationUser>>(
            Mock.Of<IUserStore<ApplicationUser>>(),
            Mock.Of<IOptions<IdentityOptions>>(),
            Mock.Of<IPasswordHasher<ApplicationUser>>(),
            Array.Empty<IUserValidator<ApplicationUser>>(),
            Array.Empty<IPasswordValidator<ApplicationUser>>(),
            Mock.Of<ILookupNormalizer>(),
            Mock.Of<IdentityErrorDescriber>(),
            Mock.Of<IServiceProvider>(),
            Mock.Of<ILogger<UserManager<ApplicationUser>>>());
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
