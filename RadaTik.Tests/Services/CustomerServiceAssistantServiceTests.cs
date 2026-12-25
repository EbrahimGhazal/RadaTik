using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services;
using RadaTik.Services.Clients;
using RadaTik.Services.CustomerService;
using ISubscriberFaultDiagnosisService = RadaTik.Services.Clients.ISubscriberFaultDiagnosisService;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class CustomerServiceAssistantServiceTests
{
    [Fact]
    public async Task StartConversation_LinksExactUserNameAndRepliesToOutageNote()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "Co" });
        db.Clients.Add(new Client
        {
            Id = 10,
            Name = "Ahmed",
            UserName = "ahmad01",
            Password = "p",
            SID = "1",
            PhoneNumber = "0944000000",
            ProfileId = 1,
            NetworkId = 1,
            IsActive = true,
            AccountExpirationDate = DateTime.Now.AddDays(20),
            LastSeenOnlineUtc = DateTime.UtcNow.AddDays(-2)
        });
        await db.SaveChangesAsync();

        Mock<IClientListQueryService> live = new();
        live.Setup(s => s.GetClientLiveSessionAsync(1, It.IsAny<Client>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClientLiveSessionInfo
            {
                Ready = true,
                IsConnected = false,
                CapturedAt = DateTimeOffset.UtcNow
            });

        Mock<IRequestNotificationService> notifications = new();
        CustomerServiceAssistantService sut = CreateSut(db, live.Object, notifications.Object);

        CustomerServiceActionResult started = await sut.StartConversationAsync(
            networkId: 1,
            createdByUserId: "emp-1",
            subject: "outage",
            contactPhoneOrUserName: "ahmad01",
            openingNote: "no net for 2 days",
            CancellationToken.None);

        Assert.True(started.Ok);
        Assert.NotNull(started.ConversationId);
        Assert.Equal(10, started.Detail!.ClientId);

        CustomerServiceConversationDetail? detail = await sut.GetConversationAsync(1, started.ConversationId!.Value);
        Assert.NotNull(detail);
        Assert.Contains(detail!.Messages, m => m.Author == CustomerServiceMessageAuthor.Assistant);
    }

    [Fact]
    public async Task CreateMaintenanceTicket_CreatesPendingRequestAndLinksConversation()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "Co" });
        db.Users.Add(new ApplicationUser
        {
            Id = "emp-1",
            UserName = "emp",
            NormalizedUserName = "EMP",
            Email = "e@t.com",
            NormalizedEmail = "E@T.COM",
            NetworkId = 1
        });
        db.Clients.Add(new Client
        {
            Id = 10,
            Name = "Ahmed",
            UserName = "ahmad01",
            Password = "p",
            SID = "1",
            PhoneNumber = "0944000000",
            ProfileId = 1,
            NetworkId = 1,
            IsActive = true
        });
        await db.SaveChangesAsync();

        Mock<IClientListQueryService> live = new();
        live.Setup(s => s.GetClientLiveSessionAsync(1, It.IsAny<Client>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClientLiveSessionInfo { Ready = true, IsConnected = false });

        Mock<IRequestNotificationService> notifications = new();
        notifications
            .Setup(n => n.NotifyMaintenanceRequestSubmittedAsync(
                It.IsAny<MaintenanceRequest>(),
                It.IsAny<int?>(),
                It.IsAny<string?>(),
                It.IsAny<string?>()))
            .Returns(Task.CompletedTask);

        CustomerServiceAssistantService sut = CreateSut(db, live.Object, notifications.Object);

        CustomerServiceActionResult started = await sut.StartConversationAsync(
            1, "emp-1", "fault", "ahmad01", null);
        CustomerServiceActionResult ticket = await sut.CreateMaintenanceTicketAsync(
            1, started.ConversationId!.Value, "emp-1", "outage from assistant");

        Assert.True(ticket.Ok);
        Assert.NotNull(ticket.MaintenanceRequestId);
        MaintenanceRequest saved = await db.MaintenanceRequests.SingleAsync();
        Assert.Equal(MaintenanceRequestStatus.Pending, saved.Status);
        Assert.Equal(10, saved.ClientId);
        Assert.Equal(ticket.MaintenanceRequestId, ticket.Detail!.LinkedMaintenanceRequestId);
    }

    [Fact]
    public async Task CreateSpeedChangeTicket_CreatesPendingRequestAndLinksConversation()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "Co" });
        db.Profiles.AddRange(
            new Profile
            {
                Id = 1,
                Name = "10M",
                Type = ProfileType.Internet,
                BillingCycle = BillingCycle.Monthly,
                Price = 100,
                DownloadSpeed = 10,
                MikroTikServerId = 5,
                IsActive = true
            },
            new Profile
            {
                Id = 2,
                Name = "20M",
                Type = ProfileType.Internet,
                BillingCycle = BillingCycle.Monthly,
                Price = 150,
                DownloadSpeed = 20,
                MikroTikServerId = 5,
                IsActive = true
            });
        db.Clients.Add(new Client
        {
            Id = 10,
            Name = "Ahmed",
            UserName = "ahmad01",
            Password = "p",
            SID = "1",
            PhoneNumber = "0944000000",
            ProfileId = 1,
            NetworkId = 1,
            MikroTikServerId = 5,
            IsActive = true
        });
        await db.SaveChangesAsync();

        Mock<IClientListQueryService> live = new();
        live.Setup(s => s.GetClientLiveSessionAsync(1, It.IsAny<Client>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClientLiveSessionInfo { Ready = true, IsConnected = true });

        Mock<IRequestNotificationService> notifications = new();
        notifications
            .Setup(n => n.NotifySpeedChangeRequestSubmittedAsync(
                It.IsAny<SpeedChangeRequest>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<int?>()))
            .Returns(Task.CompletedTask);

        CustomerServiceAssistantService sut = CreateSut(db, live.Object, notifications.Object);

        CustomerServiceActionResult started = await sut.StartConversationAsync(
            1, "emp-1", "upgrade", "ahmad01", null);
        CustomerServiceActionResult speed = await sut.CreateSpeedChangeTicketAsync(
            1, started.ConversationId!.Value, "emp-1", requestedProfileId: 2, reason: "faster");

        Assert.True(speed.Ok);
        SpeedChangeRequest saved = await db.SpeedChangeRequests.SingleAsync();
        Assert.Equal(SpeedChangeRequestStatus.Pending, saved.Status);
        Assert.Equal(10, saved.ClientId);
        Assert.Equal(1, saved.CurrentProfileId);
        Assert.Equal(2, saved.RequestedProfileId);
        Assert.Equal(saved.Id, speed.Detail!.LinkedSpeedChangeRequestId);
    }

    [Fact]
    public async Task ResumeAssistant_ReopensWaitingConversation()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "Co" });
        db.Clients.Add(new Client
        {
            Id = 10,
            Name = "Ahmed",
            UserName = "ahmad01",
            Password = "p",
            SID = "1",
            PhoneNumber = "0944000000",
            ProfileId = 1,
            NetworkId = 1,
            IsActive = true
        });
        await db.SaveChangesAsync();

        Mock<IClientListQueryService> live = new();
        live.Setup(s => s.GetClientLiveSessionAsync(1, It.IsAny<Client>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClientLiveSessionInfo { Ready = true, IsConnected = true });

        Mock<IRequestNotificationService> notifications = new();
        CustomerServiceAssistantService sut = CreateSut(db, live.Object, notifications.Object);

        CustomerServiceActionResult started = await sut.StartConversationAsync(
            1, "emp-1", "support", "ahmad01", null);
        int convId = started.ConversationId!.Value;
        await sut.HandoffToHumanAsync(1, convId, "emp-1", "needs human");

        Assert.Equal(1, await sut.CountWaitingHumanAsync(1));

        CustomerServiceActionResult resumed = await sut.ResumeAssistantAsync(1, convId, "emp-1");
        Assert.True(resumed.Ok);
        Assert.Equal(CustomerServiceConversationStatus.Open, resumed.Detail!.Status);
        Assert.Equal(0, await sut.CountWaitingHumanAsync(1));
    }

    [Fact]
    public async Task PostEmployeeMessage_RequestStatus_ReportsLinkedTickets()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "Co" });
        db.Clients.Add(new Client
        {
            Id = 10,
            Name = "Ahmed",
            UserName = "ahmad01",
            Password = "p",
            SID = "1",
            PhoneNumber = "0944000000",
            ProfileId = 1,
            NetworkId = 1,
            IsActive = true
        });
        await db.SaveChangesAsync();

        Mock<IClientListQueryService> live = new();
        live.Setup(s => s.GetClientLiveSessionAsync(1, It.IsAny<Client>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClientLiveSessionInfo { Ready = true, IsConnected = false });

        Mock<IRequestNotificationService> notifications = new();
        notifications
            .Setup(n => n.NotifyMaintenanceRequestSubmittedAsync(
                It.IsAny<MaintenanceRequest>(),
                It.IsAny<int?>(),
                It.IsAny<string?>(),
                It.IsAny<string?>()))
            .Returns(Task.CompletedTask);

        CustomerServiceAssistantService sut = CreateSut(db, live.Object, notifications.Object);

        CustomerServiceActionResult started = await sut.StartConversationAsync(
            1, "emp-1", "followup", "ahmad01", null);
        int convId = started.ConversationId!.Value;
        await sut.CreateMaintenanceTicketAsync(1, convId, "emp-1", "check");

        CustomerServiceActionResult status = await sut.PostEmployeeMessageAsync(
            1, convId, "emp-1", "شو صار بالطلب؟");

        Assert.True(status.Ok);
        Assert.Contains(status.Detail!.Messages, m =>
            m.Author == CustomerServiceMessageAuthor.Assistant
            && m.Body.Contains("صيانة", StringComparison.Ordinal));
    }

    private static CustomerServiceAssistantService CreateSut(
        ApplicationDbContext db,
        IClientListQueryService live,
        IRequestNotificationService notifications)
    {
        Mock<ICustomerServiceAiEmployeeService> ai = new();
        ai.Setup(a => a.IsEnabledForNetworkAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        Mock<ICustomerServiceTransparencyService> transparency = new();
        transparency
            .Setup(t => t.BuildBriefAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CustomerServiceTransparencyBrief
            {
                ClientId = 1,
                ClientName = "t",
                CardArabic = "بطاقة اختبار",
                GuidanceArabic = "إرشاد"
            });
        Mock<ISubscriberFaultDiagnosisService> fault = new();
        return new CustomerServiceAssistantService(
            db,
            live,
            notifications,
            ai.Object,
            transparency.Object,
            fault.Object,
            NullLogger<CustomerServiceAssistantService>.Instance);
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
