using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Moq;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services;
using RadaTik.Services.Clients;
using RadaTik.Services.CollectionPoint;
using RadaTik.Services.Notifications;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class NotificationRequestDecisionServiceTests
{
    [Fact]
    public async Task ResolveAcceptRejectCapabilities_PendingClientWallet_AllowsAcceptReject()
    {
        await using ApplicationDbContext db = CreateDb();
        db.ClientWalletTopUpRequests.Add(new ClientWalletTopUpRequest
        {
            Id = 10,
            ClientId = 1,
            NetworkId = 1,
            Amount = 100m,
            PaymentMethodId = 1,
            Status = ClientWalletTopUpRequestStatus.Pending,
            RecipientTarget = ClientWalletTopUpRecipientTarget.CompanyManager,
            RequestedByUserId = "u1",
            RequestedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        NotificationRequestDecisionService sut = CreateSut(db);
        NotificationAcceptRejectCapabilities caps = await sut.ResolveAcceptRejectCapabilitiesAsync(
            Note(NotificationType.ClientWalletTopUpRequestSubmitted, "ClientWalletTopUpRequestSubmitted:10"),
            Principal());

        Assert.True(caps.CanAccept);
        Assert.True(caps.CanReject);
        Assert.Equal("قبول", caps.AcceptLabel);
        Assert.Equal("رفض", caps.RejectLabel);
    }

    [Fact]
    public async Task ResolveAcceptRejectCapabilities_ApprovedClientWallet_Denies()
    {
        await using ApplicationDbContext db = CreateDb();
        db.ClientWalletTopUpRequests.Add(new ClientWalletTopUpRequest
        {
            Id = 11,
            ClientId = 1,
            NetworkId = 1,
            Amount = 100m,
            PaymentMethodId = 1,
            Status = ClientWalletTopUpRequestStatus.Approved,
            RecipientTarget = ClientWalletTopUpRecipientTarget.CompanyManager,
            RequestedByUserId = "u1",
            RequestedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        NotificationRequestDecisionService sut = CreateSut(db);
        NotificationAcceptRejectCapabilities caps = await sut.ResolveAcceptRejectCapabilitiesAsync(
            Note(NotificationType.ClientWalletTopUpRequestSubmitted, "ClientWalletTopUpRequestSubmitted:11"),
            Principal());

        Assert.False(caps.CanAccept);
        Assert.False(caps.CanReject);
    }

    [Fact]
    public async Task ResolveAcceptRejectCapabilities_WrongType_Denies()
    {
        await using ApplicationDbContext db = CreateDb();
        NotificationRequestDecisionService sut = CreateSut(db);

        NotificationAcceptRejectCapabilities caps = await sut.ResolveAcceptRejectCapabilitiesAsync(
            Note(NotificationType.ClientTopUpSubmitted, "ClientTopUpSubmitted:5"),
            Principal());

        Assert.False(caps.CanAccept);
        Assert.False(caps.CanReject);
        Assert.Equal("قبول الطلب", caps.AcceptLabel);
        Assert.Equal("رفض الطلب", caps.RejectLabel);
    }

    [Fact]
    public async Task ResolveAcceptRejectCapabilities_PendingSpeedChange_RequiresPermission()
    {
        await using ApplicationDbContext db = CreateDb();
        Client client = SeedClient(db);
        SpeedChangeRequest request = new()
        {
            ClientId = client.Id,
            CurrentProfileId = 1,
            RequestedProfileId = 2,
            Status = SpeedChangeRequestStatus.Pending,
            RequestDate = DateTime.UtcNow
        };
        db.SpeedChangeRequests.Add(request);
        await db.SaveChangesAsync();

        Mock<IPermissionService> permissions = new();
        permissions
            .Setup(p => p.HasPermissionAsync(It.IsAny<ClaimsPrincipal>(), "SpeedChange.Approve"))
            .ReturnsAsync(true);

        NotificationRequestDecisionService sut = CreateSut(db, permissions: permissions.Object);
        NotificationAcceptRejectCapabilities caps = await sut.ResolveAcceptRejectCapabilitiesAsync(
            Note(
                NotificationType.SpeedChangeRequestSubmitted,
                $"SpeedChangeRequestSubmitted:{request.Id}"),
            Principal());

        Assert.True(caps.CanAccept);
        Assert.True(caps.CanReject);
    }

    [Fact]
    public async Task ResolveAcceptRejectCapabilities_ApprovedSpeedChange_Denies()
    {
        await using ApplicationDbContext db = CreateDb();
        Client client = SeedClient(db);
        SpeedChangeRequest request = new()
        {
            ClientId = client.Id,
            CurrentProfileId = 1,
            RequestedProfileId = 2,
            Status = SpeedChangeRequestStatus.Approved,
            RequestDate = DateTime.UtcNow
        };
        db.SpeedChangeRequests.Add(request);
        await db.SaveChangesAsync();

        Mock<IPermissionService> permissions = new();
        permissions
            .Setup(p => p.HasPermissionAsync(It.IsAny<ClaimsPrincipal>(), "SpeedChange.Approve"))
            .ReturnsAsync(true);

        NotificationRequestDecisionService sut = CreateSut(db, permissions: permissions.Object);
        NotificationAcceptRejectCapabilities caps = await sut.ResolveAcceptRejectCapabilitiesAsync(
            Note(
                NotificationType.SpeedChangeRequestSubmitted,
                $"SpeedChangeRequestSubmitted:{request.Id}"),
            Principal());

        Assert.False(caps.CanAccept);
        Assert.False(caps.CanReject);
    }

    private static Client SeedClient(ApplicationDbContext db)
    {
        Client client = new()
        {
            Name = "مشترك",
            UserName = "user1",
            Password = "pass",
            PhoneNumber = "0700000000",
            SID = "SID-1",
            NetworkId = 1,
            ProfileId = 1,
            IsActive = true
        };
        db.Clients.Add(client);
        db.SaveChanges();
        return client;
    }

    private static NotificationRequestDecisionService CreateSut(
        ApplicationDbContext db,
        IPermissionService? permissions = null)
    {
        Mock<IPermissionService> permissionMock = new();
        permissionMock
            .Setup(p => p.HasPermissionAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<string>()))
            .ReturnsAsync(false);

        return new NotificationRequestDecisionService(
            db,
            Mock.Of<IClientWalletTopUpApprovalService>(),
            Mock.Of<ICollectionPointTopUpApprovalService>(),
            Mock.Of<IUserNotificationInboxService>(),
            permissions ?? permissionMock.Object,
            Mock.Of<ISpeedChangeRequestExecutionService>());
    }

    private static UserNotification Note(NotificationType type, string key) => new()
    {
        Id = 1,
        UserId = "u1",
        Title = "t",
        Message = "m",
        Type = type,
        Key = key,
        IsRead = false,
        CreatedAt = DateTime.UtcNow
    };

    private static ClaimsPrincipal Principal(params string[] roles)
    {
        List<Claim> claims = [new(ClaimTypes.NameIdentifier, "u1")];
        claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "test"));
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
