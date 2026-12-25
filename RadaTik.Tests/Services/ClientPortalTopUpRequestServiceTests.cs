using Microsoft.EntityFrameworkCore;
using Moq;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services;
using RadaTik.Services.Clients;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class ClientPortalTopUpRequestServiceTests
{
    [Fact]
    public async Task ResolveNetworkIdAsync_UsesClientNetwork()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 4, Name = "N", Balance = 0 });
        db.Clients.Add(new Client
        {
            Id = 1,
            Name = "c",
            UserName = "u",
            Password = "p",
            SID = "1",
            PhoneNumber = "0",
            NetworkId = 4,
            IsActive = true
        });
        await db.SaveChangesAsync();

        ClientPortalTopUpRequestService sut = new(db, new Mock<IRequestNotificationService>().Object);
        int? networkId = await sut.ResolveNetworkIdAsync(1);

        Assert.Equal(4, networkId);
    }

    [Fact]
    public async Task BuildFormAsync_WithNoPaymentMethods_ReturnsEmptyOptions()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 4, Name = "N", Balance = 0 });
        Client client = new()
        {
            Id = 1,
            Name = "c",
            UserName = "u",
            Password = "p",
            SID = "1",
            PhoneNumber = "0",
            NetworkId = 4,
            Balance = 50,
            IsActive = true
        };
        db.Clients.Add(client);
        await db.SaveChangesAsync();

        ClientPortalTopUpRequestService sut = new(db, new Mock<IRequestNotificationService>().Object);
        var model = await sut.BuildFormAsync(client, 4);

        Assert.Equal(50, model.WalletBalance);
        Assert.Empty(model.PaymentMethodOptions);
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
