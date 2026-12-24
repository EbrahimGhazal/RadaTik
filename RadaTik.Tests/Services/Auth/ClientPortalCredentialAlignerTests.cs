using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services.Auth;
using Xunit;

namespace RadaTik.Tests.Services.Auth;

public class ClientPortalCredentialAlignerTests
{
    [Fact]
    public async Task EnsureFromClientCredentials_WhenPasswordMatchesAndNoUser_CreatesPortalAccount()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Clients.Add(CreateClient(10, "test", "test1234"));
        await db.SaveChangesAsync();

        ApplicationUser? created = null;
        Mock<UserManager<ApplicationUser>> userManager = BuildUserManagerMock();
        userManager.Setup(m => m.Users).Returns(db.Users);
        userManager.Setup(m => m.FindByNameAsync("test")).ReturnsAsync((ApplicationUser?)null);
        userManager
            .Setup(m => m.CreateAsync(It.IsAny<ApplicationUser>(), "test1234"))
            .Callback<ApplicationUser, string>((u, _) => created = u)
            .ReturnsAsync(IdentityResult.Success);
        userManager
            .Setup(m => m.AddToRoleAsync(It.IsAny<ApplicationUser>(), "Client"))
            .ReturnsAsync(IdentityResult.Success);

        ClientPortalCredentialAligner aligner = new(
            userManager.Object,
            db,
            NullLogger<ClientPortalCredentialAligner>.Instance);

        ApplicationUser? result = await aligner.EnsureFromClientCredentialsAsync("test", "test1234");

        Assert.NotNull(result);
        Assert.NotNull(created);
        Assert.Equal(10, created!.ClientId);
        Assert.Equal("test", created.UserName);
        Assert.False(created.MustChangePassword);
        userManager.Verify(m => m.CreateAsync(It.IsAny<ApplicationUser>(), "test1234"), Times.Once);
    }

    [Fact]
    public async Task EnsureFromClientCredentials_WhenPasswordDoesNotMatch_ReturnsNull()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Clients.Add(CreateClient(11, "test", "test"));
        await db.SaveChangesAsync();

        Mock<UserManager<ApplicationUser>> userManager = BuildUserManagerMock();
        ClientPortalCredentialAligner aligner = new(
            userManager.Object,
            db,
            NullLogger<ClientPortalCredentialAligner>.Instance);

        ApplicationUser? result = await aligner.EnsureFromClientCredentialsAsync("test", "wrong");

        Assert.Null(result);
        userManager.Verify(m => m.CreateAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task TrySyncPasswordFromLinkedClient_WhenMikroTikPasswordMatches_ResetsIdentityPassword()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Clients.Add(CreateClient(12, "test", "test1234"));
        await db.SaveChangesAsync();

        ApplicationUser user = new()
        {
            Id = "u-12",
            UserName = "test",
            ClientId = 12,
            MustChangePassword = true
        };

        Mock<UserManager<ApplicationUser>> userManager = BuildUserManagerMock();
        userManager.Setup(m => m.CheckPasswordAsync(user, "test1234")).ReturnsAsync(false);
        userManager.Setup(m => m.GeneratePasswordResetTokenAsync(user)).ReturnsAsync("token");
        userManager.Setup(m => m.ResetPasswordAsync(user, "token", "test1234")).ReturnsAsync(IdentityResult.Success);
        userManager.Setup(m => m.UpdateAsync(user)).ReturnsAsync(IdentityResult.Success);
        userManager.Setup(m => m.IsLockedOutAsync(user)).ReturnsAsync(true);
        userManager.Setup(m => m.SetLockoutEndDateAsync(user, null)).ReturnsAsync(IdentityResult.Success);
        userManager.Setup(m => m.GetAccessFailedCountAsync(user)).ReturnsAsync(5);
        userManager.Setup(m => m.ResetAccessFailedCountAsync(user)).ReturnsAsync(IdentityResult.Success);

        ClientPortalCredentialAligner aligner = new(
            userManager.Object,
            db,
            NullLogger<ClientPortalCredentialAligner>.Instance);

        bool synced = await aligner.TrySyncPasswordFromLinkedClientAsync(user, "test1234");

        Assert.True(synced);
        Assert.False(user.MustChangePassword);
        userManager.Verify(m => m.ResetPasswordAsync(user, "token", "test1234"), Times.Once);
        userManager.Verify(m => m.SetLockoutEndDateAsync(user, null), Times.Once);
        userManager.Verify(m => m.ResetAccessFailedCountAsync(user), Times.Once);
    }

    [Fact]
    public async Task EnsureFromClientCredentials_WhenMikroTikPasswordIsShort_CreatesPortalAccount()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Clients.Add(CreateClient(13, "short", "test"));
        await db.SaveChangesAsync();

        Mock<UserManager<ApplicationUser>> userManager = BuildUserManagerMock();
        userManager.Setup(m => m.Users).Returns(db.Users);
        userManager.Setup(m => m.FindByNameAsync("short")).ReturnsAsync((ApplicationUser?)null);
        userManager
            .Setup(m => m.CreateAsync(It.IsAny<ApplicationUser>(), "test"))
            .ReturnsAsync(IdentityResult.Success);
        userManager
            .Setup(m => m.AddToRoleAsync(It.IsAny<ApplicationUser>(), "Client"))
            .ReturnsAsync(IdentityResult.Success);

        ClientPortalCredentialAligner aligner = new(
            userManager.Object,
            db,
            NullLogger<ClientPortalCredentialAligner>.Instance);

        ApplicationUser? result = await aligner.EnsureFromClientCredentialsAsync("short", "test");

        Assert.NotNull(result);
        userManager.Verify(m => m.CreateAsync(It.IsAny<ApplicationUser>(), "test"), Times.Once);
    }

    [Fact]
    public async Task TrySyncPasswordFromLinkedClient_WhenShortMikroTikPasswordMatches_ResetsIdentityPassword()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Clients.Add(CreateClient(14, "short", "test"));
        await db.SaveChangesAsync();

        ApplicationUser user = new()
        {
            Id = "u-14",
            UserName = "short",
            ClientId = 14
        };

        Mock<UserManager<ApplicationUser>> userManager = BuildUserManagerMock();
        userManager.Setup(m => m.CheckPasswordAsync(user, "test")).ReturnsAsync(false);
        userManager.Setup(m => m.GeneratePasswordResetTokenAsync(user)).ReturnsAsync("token");
        userManager.Setup(m => m.ResetPasswordAsync(user, "token", "test")).ReturnsAsync(IdentityResult.Success);
        userManager.Setup(m => m.IsLockedOutAsync(user)).ReturnsAsync(false);
        userManager.Setup(m => m.GetAccessFailedCountAsync(user)).ReturnsAsync(0);

        ClientPortalCredentialAligner aligner = new(
            userManager.Object,
            db,
            NullLogger<ClientPortalCredentialAligner>.Instance);

        bool synced = await aligner.TrySyncPasswordFromLinkedClientAsync(user, "test");

        Assert.True(synced);
        userManager.Verify(m => m.ResetPasswordAsync(user, "token", "test"), Times.Once);
    }

    [Fact]
    public void CredentialAligner_ClearsLockoutAndRespectsIdentitySyncMinimumLength()
    {
        string aligner = File.ReadAllText(
            Path.Combine(FindRepoRoot(), "RadaTik", "Services", "Auth", "ClientPortalCredentialAligner.cs"));
        string passwordRules = File.ReadAllText(
            Path.Combine(FindRepoRoot(), "RadaTik", "Security", "ClientPasswordRules.cs"));

        Assert.Contains("IClientPortalCredentialAligner", aligner);
        Assert.Contains("IsLockedOutAsync", aligner);
        Assert.Contains("SetLockoutEndDateAsync", aligner);
        Assert.Contains("IdentitySyncMinimumLength", passwordRules);
    }

    private static Client CreateClient(int id, string userName, string password) => new()
    {
        Id = id,
        Name = "Test Client",
        SID = $"100000000{id}",
        UserName = userName,
        Password = password,
        PhoneNumber = "0991234567",
        ProfileId = 1,
        NetworkId = 1,
        IsActive = true
    };

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }

    private static Mock<UserManager<ApplicationUser>> BuildUserManagerMock()
    {
        Mock<IUserStore<ApplicationUser>> store = new();
        return new Mock<UserManager<ApplicationUser>>(
            store.Object, null!, null!, null!, null!, null!, null!, null!, null!);
    }

    private static string FindRepoRoot()
    {
        string dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            if (File.Exists(Path.Combine(dir, "RadaTik", "RadaTik.csproj")))
            {
                return dir;
            }

            dir = Directory.GetParent(dir)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("Repo root not found");
    }
}
