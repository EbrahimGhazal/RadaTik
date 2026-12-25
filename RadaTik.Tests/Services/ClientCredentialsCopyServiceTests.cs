using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services.Clients;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class ClientCredentialsCopyServiceTests
{
    [Fact]
    public async Task GetCredentialsAsync_MissingClient_Fails()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "N", Balance = 0 });
        await db.SaveChangesAsync();

        ClientCredentialsCopyService sut = new(db, NullLogger<ClientCredentialsCopyService>.Instance);
        ClientCopyCredentialsResult result = await sut.GetCredentialsAsync(1, 99);

        Assert.False(result.Success);
        Assert.Equal("المشترك غير موجود.", result.Message);
    }

    [Fact]
    public async Task GetCredentialsAsync_ReturnsPlainCredentials()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "N", Balance = 0 });
        db.Profiles.Add(new Profile { Id = 1, Name = "P", NetworkId = 1 });
        string protectedPassword = SensitiveDataProtector.Protect("secret-pass");
        db.Clients.Add(new Client
        {
            Id = 7,
            Name = "c",
            UserName = "user7",
            Password = protectedPassword,
            SID = "7",
            PhoneNumber = "0",
            ProfileId = 1,
            NetworkId = 1,
            IsActive = true
        });
        await db.SaveChangesAsync();

        ClientCredentialsCopyService sut = new(db, NullLogger<ClientCredentialsCopyService>.Instance);
        ClientCopyCredentialsResult result = await sut.GetCredentialsAsync(1, 7);

        Assert.True(result.Success);
        Assert.Equal("user7", result.UserName);
        Assert.True(result.PasswordAvailable);
        Assert.Equal("secret-pass", result.Password);
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
