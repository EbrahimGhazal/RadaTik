using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services.Clients;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class SpeedChangeRequestExecutionServiceTests
{
    [Fact]
    public async Task Approve_WithoutApply_MarksApprovedOnly()
    {
        await using ApplicationDbContext db = CreateDb();
        Client client = SeedClient(db);
        SpeedChangeRequest request = SeedPendingRequest(db, client);

        Mock<IClientMikroTikLifecycleService> lifecycle = new();
        SpeedChangeRequestExecutionService sut = new(
            db,
            lifecycle.Object,
            NullLogger<SpeedChangeRequestExecutionService>.Instance);

        SpeedChangeExecutionResult result = await sut.ApproveAsync(
            request.Id,
            actorUserId: "mgr-1",
            adminNotes: "ok",
            applyNow: false);

        Assert.True(result.Success);
        Assert.Equal(SpeedChangeRequestStatus.Approved, result.NewStatus);
        SpeedChangeRequest saved = await db.SpeedChangeRequests.SingleAsync();
        Assert.Equal(SpeedChangeRequestStatus.Approved, saved.Status);
        Assert.Null(saved.ImplementedDate);
        lifecycle.Verify(
            x => x.BulkChangeProfileAsync(
                It.IsAny<int>(),
                It.IsAny<IReadOnlyList<int>?>(),
                It.IsAny<int>(),
                It.IsAny<IReadOnlyDictionary<int, IReadOnlyList<int>>?>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Approve_WithApply_UpdatesProfileAndMarksImplemented()
    {
        await using ApplicationDbContext db = CreateDb();
        Client client = SeedClient(db);
        SpeedChangeRequest request = SeedPendingRequest(db, client);

        Mock<IClientMikroTikLifecycleService> lifecycle = new();
        lifecycle
            .Setup(x => x.BulkChangeProfileAsync(
                client.NetworkId!.Value,
                It.Is<IReadOnlyList<int>?>(ids => ids != null && ids.Single() == client.Id),
                request.RequestedProfileId,
                It.IsAny<IReadOnlyDictionary<int, IReadOnlyList<int>>?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(BulkChangeProfileResult.Ok(
                1, 1, 1, 0, client.MikroTikServerId!.Value, "20M", "ok"));

        SpeedChangeRequestExecutionService sut = new(
            db,
            lifecycle.Object,
            NullLogger<SpeedChangeRequestExecutionService>.Instance);

        SpeedChangeExecutionResult result = await sut.ApproveAsync(
            request.Id,
            actorUserId: "mgr-1",
            adminNotes: "نفّذ",
            applyNow: true);

        Assert.True(result.Success);
        Assert.Equal(SpeedChangeRequestStatus.Implemented, result.NewStatus);
        SpeedChangeRequest saved = await db.SpeedChangeRequests.SingleAsync();
        Assert.Equal(SpeedChangeRequestStatus.Implemented, saved.Status);
        Assert.NotNull(saved.ImplementedDate);
        Assert.Equal("mgr-1", saved.ImplementedById);
        Assert.Equal("نفّذ", saved.AdminNotes);
        lifecycle.VerifyAll();
    }

    [Fact]
    public async Task Approve_WithApplyFailure_LeavesRequestPending()
    {
        await using ApplicationDbContext db = CreateDb();
        Client client = SeedClient(db);
        SpeedChangeRequest request = SeedPendingRequest(db, client);

        Mock<IClientMikroTikLifecycleService> lifecycle = new();
        lifecycle
            .Setup(x => x.BulkChangeProfileAsync(
                It.IsAny<int>(),
                It.IsAny<IReadOnlyList<int>?>(),
                It.IsAny<int>(),
                It.IsAny<IReadOnlyDictionary<int, IReadOnlyList<int>>?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(BulkChangeProfileResult.Fail("السيرفر غير متاح"));

        SpeedChangeRequestExecutionService sut = new(
            db,
            lifecycle.Object,
            NullLogger<SpeedChangeRequestExecutionService>.Instance);

        SpeedChangeExecutionResult result = await sut.ApproveAsync(
            request.Id,
            actorUserId: "mgr-1",
            adminNotes: null,
            applyNow: true);

        Assert.False(result.Success);
        Assert.Contains("السيرفر غير متاح", result.Message);
        SpeedChangeRequest saved = await db.SpeedChangeRequests.SingleAsync();
        Assert.Equal(SpeedChangeRequestStatus.Pending, saved.Status);
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase("speed-change-" + Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }

    private static Client SeedClient(ApplicationDbContext db)
    {
        Network network = new() { Id = 10, Name = "Net" };
        MikroTikServer server = new()
        {
            Id = 5,
            Name = "Tower",
            Host = "10.0.0.1",
            User = "admin",
            Pass = "secret",
            NetworkId = 10,
            IsActive = true
        };
        Profile current = new()
        {
            Id = 1,
            Name = "10M",
            IsActive = true,
            MikroTikServerId = 5,
            NetworkId = 10
        };
        Profile requested = new()
        {
            Id = 2,
            Name = "20M",
            IsActive = true,
            MikroTikServerId = 5,
            NetworkId = 10
        };
        Client client = new()
        {
            Id = 100,
            Name = "مشترك",
            UserName = "user100",
            Password = "pass",
            PhoneNumber = "0700000000",
            SID = "SID-100",
            NetworkId = 10,
            MikroTikServerId = 5,
            ProfileId = 1,
            ProfileName = "10M",
            IsActive = true
        };

        db.Networks.Add(network);
        db.MikroTikServers.Add(server);
        db.Profiles.AddRange(current, requested);
        db.Clients.Add(client);
        db.SaveChanges();
        return client;
    }

    private static SpeedChangeRequest SeedPendingRequest(ApplicationDbContext db, Client client)
    {
        SpeedChangeRequest request = new()
        {
            ClientId = client.Id,
            CurrentProfileId = client.ProfileId,
            RequestedProfileId = 2,
            Status = SpeedChangeRequestStatus.Pending,
            RequestDate = DateTime.Now,
            Reason = "اختبار"
        };
        db.SpeedChangeRequests.Add(request);
        db.SaveChanges();
        return request;
    }
}
