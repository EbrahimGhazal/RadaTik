using Microsoft.EntityFrameworkCore;
using Moq;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services.Clients;
using RadaTik.Services.MikroTik;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class ClientMikroTikRenewalServiceTests
{
    [Fact]
    public async Task RenewOneMonthAsync_ClientMissing_ReturnsNotFound()
    {
        await using ApplicationDbContext db = CreateDb();
        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        ClientMikroTikRenewalService sut = new(db, mikroTik.Object);

        ClientOperationOutcome outcome = await sut.RenewOneMonthAsync(99, 10);

        Assert.True(outcome.NotFound);
        mikroTik.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task QuickExtendAsync_WithoutServer_ExtendsLocally()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Clients.Add(new Client
        {
            Id = 1,
            Name = "Ali",
            UserName = "user-a",
            Password = "pass",
            SID = "1234567890",
            PhoneNumber = "0999999999",
            NetworkId = 10,
            ProfileId = 1,
            IsActive = false,
            AccountExpirationDate = new DateTime(2027, 6, 1),
            ConnectionStatus = "معطل"
        });
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        ClientMikroTikRenewalService sut = new(db, mikroTik.Object);

        ClientOperationOutcome outcome = await sut.QuickExtendAsync(1, 10, days: 5);

        Assert.True(outcome.IsSuccess, outcome.ErrorMessage);
        Client? renewed = await db.Clients.FindAsync(1);
        Assert.NotNull(renewed);
        Assert.Equal(new DateTime(2027, 6, 6), renewed.AccountExpirationDate);
        Assert.True(renewed.IsActive);
        mikroTik.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task BulkRenewOneMonthAsync_NoSelection_ReturnsFail()
    {
        await using ApplicationDbContext db = CreateDb();
        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        ClientMikroTikRenewalService sut = new(db, mikroTik.Object);

        BulkRenewClientsResult result = await sut.BulkRenewOneMonthAsync(10, Array.Empty<int>());

        Assert.False(result.Success);
        Assert.Contains("تحديد", result.Message);
        mikroTik.VerifyNoOtherCalls();
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
