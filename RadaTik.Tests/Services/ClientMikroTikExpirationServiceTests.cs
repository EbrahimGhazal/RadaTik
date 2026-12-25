using Microsoft.EntityFrameworkCore;
using Moq;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services.Clients;
using RadaTik.Services.MikroTik;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class ClientMikroTikExpirationServiceTests
{
    [Fact]
    public async Task SetAccountExpirationDateAsync_ClientMissing_ReturnsNotFound()
    {
        await using ApplicationDbContext db = CreateDb();
        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        ClientMikroTikExpirationService sut = new(db, mikroTik.Object);

        ClientOperationOutcome outcome = await sut.SetAccountExpirationDateAsync(
            42, 10, new DateTime(2026, 12, 1));

        Assert.True(outcome.NotFound);
        mikroTik.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SetAccountExpirationDateAsync_UpdatesDateAndActivates()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Clients.Add(new Client
        {
            Id = 1,
            Name = "Sara",
            UserName = "sara",
            Password = "pass",
            SID = "1234567890",
            PhoneNumber = "0999999999",
            NetworkId = 10,
            ProfileId = 1,
            IsActive = false,
            AccountExpirationDate = new DateTime(2026, 1, 1),
            ConnectionStatus = "منتهي الصلاحية"
        });
        await db.SaveChangesAsync();

        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        ClientMikroTikExpirationService sut = new(db, mikroTik.Object);

        DateTime newDate = new(2027, 6, 15);
        ClientOperationOutcome outcome = await sut.SetAccountExpirationDateAsync(1, 10, newDate);

        Assert.True(outcome.IsSuccess);
        Client? updated = await db.Clients.FindAsync(1);
        Assert.NotNull(updated);
        Assert.Equal(newDate.Date, updated.AccountExpirationDate);
        Assert.True(updated.IsActive);
        mikroTik.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task BulkSetAccountExpirationAsync_NoSelection_ReturnsFail()
    {
        await using ApplicationDbContext db = CreateDb();
        Mock<IMikroTikPppoeUserService> mikroTik = new(MockBehavior.Strict);
        ClientMikroTikExpirationService sut = new(db, mikroTik.Object);

        BulkExpirationUpdateResult result = await sut.BulkSetAccountExpirationAsync(
            10, Array.Empty<int>(), new DateTime(2026, 12, 1), applyToAllInNetwork: false);

        Assert.False(result.Success);
        Assert.Contains("تحديد", result.Message);
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
