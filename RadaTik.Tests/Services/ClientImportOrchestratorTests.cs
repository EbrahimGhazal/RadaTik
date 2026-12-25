using Microsoft.EntityFrameworkCore;
using Moq;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services;
using RadaTik.Services.Clients;
using RadaTik.Services.MikroTik;
using RadaTik.Services.PricingPolicies;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class ClientImportOrchestratorTests
{
    [Fact]
    public async Task ExecuteImportAsync_NoImportableUsers_ReturnsFailed()
    {
        await using ApplicationDbContext db = CreateDb();
        db.MikroTikServers.Add(new MikroTikServer
        {
            Id = 1,
            Name = "S1",
            NetworkId = 2,
            Host = "1.1.1.1",
            User = "admin",
            Pass = "pass"
        });
        await db.SaveChangesAsync();

        Mock<IMikroTikUserImportService> import = new(MockBehavior.Strict);
        import
            .Setup(i => i.BuildUsersImportPreviewAsync(1, 2))
            .ReturnsAsync(new ImportUsersPreviewResult { ImportableUsersCount = 0 });

        Mock<IUsageBasedSubscriptionChargeService> charges = new(MockBehavior.Strict);
        ClientImportOrchestrator sut = new(db, import.Object, charges.Object);

        ClientImportOutcome outcome = await sut.ExecuteImportAsync(1, 2, "actor-1", rejectWhenProfilesMissing: false);

        Assert.False(outcome.Success);
        import.Verify(i => i.ImportAllUsersToDatabase(It.IsAny<int>(), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task ExecuteImportAsync_SkipLivePreview_ImportsWithoutSecondMikroTikPreview()
    {
        await using ApplicationDbContext db = CreateDb();
        db.MikroTikServers.Add(new MikroTikServer
        {
            Id = 1,
            Name = "S1",
            NetworkId = 2,
            Host = "1.1.1.1",
            User = "admin",
            Pass = "pass"
        });
        await db.SaveChangesAsync();

        Mock<IMikroTikUserImportService> import = new(MockBehavior.Strict);
        import
            .Setup(i => i.ImportAllUsersToDatabase(1, 2))
            .ReturnsAsync(new ImportUsersResult
            {
                Success = true,
                Message = "تم",
                AddedCount = 0
            });

        Mock<IUsageBasedSubscriptionChargeService> charges = new(MockBehavior.Strict);
        ClientImportOrchestrator sut = new(db, import.Object, charges.Object);

        ClientImportOutcome outcome = await sut.ExecuteImportAsync(
            1,
            2,
            "actor-1",
            rejectWhenProfilesMissing: true,
            skipLivePreview: true,
            expectedBillableCount: 0);

        Assert.True(outcome.Success);
        import.Verify(i => i.BuildUsersImportPreviewAsync(It.IsAny<int>(), It.IsAny<int>()), Times.Never);
        import.Verify(i => i.ImportAllUsersToDatabase(1, 2), Times.Once);
    }

    [Fact]
    public async Task ExecuteImportAsync_MissingProfiles_RejectedWhenFlagEnabled()
    {
        await using ApplicationDbContext db = CreateDb();
        db.MikroTikServers.Add(new MikroTikServer
        {
            Id = 1,
            Name = "S1",
            NetworkId = 2,
            Host = "1.1.1.1",
            User = "admin",
            Pass = "pass"
        });
        await db.SaveChangesAsync();

        Mock<IMikroTikUserImportService> import = new(MockBehavior.Strict);
        import
            .Setup(i => i.BuildUsersImportPreviewAsync(1, 2))
            .ReturnsAsync(new ImportUsersPreviewResult
            {
                ImportableUsersCount = 5,
                MissingProfileCount = 2,
                MissingProfileNames = ["50M", "100M"]
            });

        Mock<IUsageBasedSubscriptionChargeService> charges = new(MockBehavior.Strict);
        ClientImportOrchestrator sut = new(db, import.Object, charges.Object);

        ClientImportOutcome outcome = await sut.ExecuteImportAsync(1, 2, "actor-1", rejectWhenProfilesMissing: true);

        Assert.False(outcome.Success);
        Assert.Contains("البروفايلات", outcome.ErrorMessage);
        Assert.Contains("50M", outcome.ErrorMessage);
        Assert.Contains("لن يُنشأ أي بروفايل تلقائياً", outcome.ErrorMessage);
        import.Verify(i => i.ImportAllUsersToDatabase(It.IsAny<int>(), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task ReconnectServerPreviewAsync_WhenServerMissing_ReturnsNull()
    {
        await using ApplicationDbContext db = CreateDb();
        Mock<IMikroTikUserImportService> import = new(MockBehavior.Strict);
        Mock<IUsageBasedSubscriptionChargeService> charges = new(MockBehavior.Strict);
        ClientImportOrchestrator sut = new(db, import.Object, charges.Object);

        MikroTikServerUsersImportContext? context = await sut.ReconnectServerPreviewAsync(99, 2);

        Assert.Null(context);
        import.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ReconnectServerPreviewAsync_WhenReachable_ReturnsConnectedPreview()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 2, Name = "Net" });
        db.MikroTikServers.Add(new MikroTikServer
        {
            Id = 1,
            Name = "S1",
            NetworkId = 2,
            Host = "1.1.1.1",
            User = "admin",
            Pass = "pass"
        });
        await db.SaveChangesAsync();

        Mock<IMikroTikUserImportService> import = new(MockBehavior.Strict);
        import
            .Setup(i => i.BuildUsersImportPreviewAsync(1, 2))
            .ReturnsAsync(new ImportUsersPreviewResult
            {
                TotalUsersOnServer = 3,
                ImportableUsersCount = 2,
                HasConnectionError = false
            });

        Mock<IUsageBasedSubscriptionChargeService> charges = new(MockBehavior.Strict);
        charges
            .Setup(c => c.EstimateImportChargeAsync(2, PricingChargeUnit.PerSubscriber, 2, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UsageImportChargeEstimate { RequiredAmountSyp = 20m, UnitPriceSyp = 10m, WalletBalance = 100m });
        charges
            .Setup(c => c.EstimateImportChargeAsync(2, PricingChargeUnit.PerSubscriber, 1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UsageImportChargeEstimate { RequiredAmountSyp = 10m, UnitPriceSyp = 10m, WalletBalance = 100m });

        ClientImportOrchestrator sut = new(db, import.Object, charges.Object);
        MikroTikServerUsersImportContext? context = await sut.ReconnectServerPreviewAsync(1, 2);

        Assert.NotNull(context);
        Assert.False(context!.Preview.HasConnectionError);
        Assert.Equal(2, context.Preview.ImportableUsersCount);
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
