using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Moq;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using RadaTik.Services.Clients;
using RadaTik.Services.CollectionPoint;
using RadaTik.Services.JoinRequests;
using RadaTik.Services.Notifications;
using RadaTik.Security;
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

        IReadOnlyDictionary<int, NotificationAcceptRejectCapabilities> many =
            await sut.ResolveManyAsync(
                [Note(NotificationType.ClientWalletTopUpRequestSubmitted, "ClientWalletTopUpRequestSubmitted:10")],
                Principal());
        Assert.True(many[1].CanAccept);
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

    [Fact]
    public async Task ResolveAcceptRejectCapabilities_PendingClientJoin_AllowsCompanyAdmin()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "شبكة" });
        db.JoinRequests.Add(new JoinRequest
        {
            Id = 21,
            RequestType = JoinRequestType.Client,
            FullName = "مشترك جديد",
            Email = "join@example.com",
            PhoneNumber = "0999000001",
            NetworkId = 1,
            Status = JoinRequestStatus.Pending,
            CreatedDate = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        Mock<UserManager<ApplicationUser>> users = CreateUserManager();
        users.Setup(m => m.FindByIdAsync("u1")).ReturnsAsync(new ApplicationUser
        {
            Id = "u1",
            NetworkId = 1
        });

        NotificationRequestDecisionService sut = CreateSut(db, users: users.Object);
        NotificationAcceptRejectCapabilities caps = await sut.ResolveAcceptRejectCapabilitiesAsync(
            Note(NotificationType.ClientJoinRequestSubmitted, "ClientJoinRequestSubmitted:21"),
            Principal(RoleNames.NetworkAdministrator));

        Assert.True(caps.CanAccept);
        Assert.True(caps.CanReject);
    }

    [Fact]
    public async Task AcceptAsync_PendingClientJoin_ApprovesRequest()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "شبكة" });
        db.JoinRequests.Add(new JoinRequest
        {
            Id = 22,
            RequestType = JoinRequestType.Client,
            FullName = "مشترك جديد",
            Email = "join2@example.com",
            PhoneNumber = "0999000002",
            NetworkId = 1,
            Status = JoinRequestStatus.Pending,
            CreatedDate = DateTime.UtcNow
        });
        UserNotification note = Note(NotificationType.ClientJoinRequestSubmitted, "ClientJoinRequestSubmitted:22");
        db.UserNotifications.Add(note);
        await db.SaveChangesAsync();

        NotificationRequestDecisionService sut = CreateSut(db);
        NotificationRequestDecisionResult result = await sut.AcceptAsync(
            note,
            new ApplicationUser { Id = "u1", NetworkId = 1 },
            Principal(RoleNames.NetworkAdministrator));

        Assert.Equal("تم قبول طلب الانضمام.", result.SuccessMessage);
        Assert.Equal(JoinRequestStatus.Approved, (await db.JoinRequests.FindAsync(22))!.Status);
        Assert.True((await db.UserNotifications.FindAsync(1))!.IsRead);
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
        IPermissionService? permissions = null,
        UserManager<ApplicationUser>? users = null)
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
            Mock.Of<ISpeedChangeRequestExecutionService>(),
            new JoinRequestNotificationDecisionService(
                db,
                users ?? CreateUserManager().Object,
                Mock.Of<ISystemAdminPricingReadinessService>(),
                NullLogger<JoinRequestNotificationDecisionService>.Instance));
    }

    private static Mock<UserManager<ApplicationUser>> CreateUserManager()
    {
        Mock<IUserStore<ApplicationUser>> store = new();
        return new Mock<UserManager<ApplicationUser>>(
            store.Object, null!, null!, null!, null!, null!, null!, null!, null!);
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
