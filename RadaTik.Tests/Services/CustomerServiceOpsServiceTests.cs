using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services;
using RadaTik.Services.CustomerService;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class CustomerServiceOpsServiceTests
{
    [Fact]
    public async Task RunBackgroundCycle_CreatesProactiveConversationForLongOfflineClient()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "Co", ManagerUserId = "mgr-1" });
        db.Users.Add(new ApplicationUser
        {
            Id = "mgr-1",
            UserName = "mgr",
            NormalizedUserName = "MGR",
            Email = "m@t.com",
            NormalizedEmail = "M@T.COM",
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
            IsActive = true,
            LastSeenOnlineUtc = DateTime.UtcNow.AddDays(-3)
        });
        db.NetworkCustomerServiceSettings.Add(new NetworkCustomerServiceSettings
        {
            NetworkId = 1,
            ProactiveOfflineEnabled = true,
            OfflineThresholdDays = 2,
            CreateConversationOnOffline = true,
            NotifyStaffOnOffline = true,
            DailySummaryEnabled = false,
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        CustomerServiceOpsService sut = CreateSut(db);

        await sut.RunBackgroundCycleAsync();

        CustomerServiceConversation? conv = await db.CustomerServiceConversations.SingleOrDefaultAsync();
        Assert.NotNull(conv);
        Assert.True(conv!.IsProactive);
        Assert.Equal(10, conv.ClientId);
        Assert.Equal(1, await db.CustomerServiceOutreachLogs.CountAsync());
        Assert.True(await db.UserNotifications.AnyAsync(n => n.Type == NotificationType.CustomerServiceOfflineOutreach));
    }

    [Fact]
    public async Task BuildDailySummary_CountsWaitingAndOpen()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "Co", ManagerUserId = "mgr-1" });
        db.Users.Add(new ApplicationUser
        {
            Id = "mgr-1",
            UserName = "mgr",
            NormalizedUserName = "MGR",
            Email = "m@t.com",
            NormalizedEmail = "M@T.COM",
            NetworkId = 1
        });
        db.CustomerServiceConversations.AddRange(
            new CustomerServiceConversation
            {
                NetworkId = 1,
                CreatedByUserId = "mgr-1",
                Status = CustomerServiceConversationStatus.Open,
                Subject = "a",
                CreatedAtUtc = DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow
            },
            new CustomerServiceConversation
            {
                NetworkId = 1,
                CreatedByUserId = "mgr-1",
                Status = CustomerServiceConversationStatus.WaitingHuman,
                Subject = "b",
                CreatedAtUtc = DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow
            });
        await db.SaveChangesAsync();

        CustomerServiceOpsService sut = CreateSut(db);

        CustomerServiceDailySummary summary = await sut.BuildDailySummaryAsync(1);
        Assert.Equal(1, summary.OpenConversations);
        Assert.Equal(1, summary.WaitingHuman);
        Assert.Contains("بانتظار موظف", summary.TextArabic);
    }

    [Fact]
    public async Task IngestTelegramUpdate_CreatesWaitingConversation()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "Co", ManagerUserId = "mgr-1" });
        db.Users.Add(new ApplicationUser
        {
            Id = "mgr-1",
            UserName = "mgr",
            NormalizedUserName = "MGR",
            Email = "m@t.com",
            NormalizedEmail = "M@T.COM",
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
            IsActive = true,
            TelegramChatId = "999001"
        });
        db.NetworkClientRenewalReminderSettings.Add(new NetworkClientRenewalReminderSettings
        {
            NetworkId = 1,
            TelegramBotToken = "123456:ABC-DEF_token_suffixXX",
            SendTelegram = true,
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        CustomerServiceOpsService sut = CreateSut(db);

        CustomerServiceActionResult result = await sut.IngestTelegramUpdateAsync(
            "suffixXX",
            999001,
            "no internet");

        Assert.True(result.Ok);
        CustomerServiceConversation conv = await db.CustomerServiceConversations.SingleAsync();
        Assert.Equal(CustomerServiceChannel.Telegram, conv.Channel);
        Assert.Equal(CustomerServiceConversationStatus.WaitingHuman, conv.Status);
        Assert.Contains(await db.CustomerServiceMessages.ToListAsync(),
            m => m.Author == CustomerServiceMessageAuthor.Customer && m.Body.Contains("no internet"));
    }

    [Fact]
    public async Task IngestTelegramUpdate_WithAiEnabled_KeepsOpenAndCallsAi()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "Co", ManagerUserId = "mgr-1" });
        db.Users.Add(new ApplicationUser
        {
            Id = "mgr-1",
            UserName = "mgr",
            NormalizedUserName = "MGR",
            Email = "m@t.com",
            NormalizedEmail = "M@T.COM",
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
            IsActive = true,
            TelegramChatId = "999001"
        });
        db.NetworkClientRenewalReminderSettings.Add(new NetworkClientRenewalReminderSettings
        {
            NetworkId = 1,
            TelegramBotToken = "123456:ABC-DEF_token_suffixXX",
            SendTelegram = true,
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        Mock<IHttpClientFactory> http = new();
        Mock<ICustomerServiceAiEmployeeService> ai = new();
        ai.Setup(a => a.IsEnabledForNetworkAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        ai.Setup(a => a.HandleCustomerTurnAsync(
                It.IsAny<int>(),
                It.IsAny<int>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<bool>(),
                It.IsAny<CancellationToken>(),
                It.IsAny<int?>(),
                It.IsAny<string?>(),
                It.IsAny<bool>(),
                It.IsAny<bool>(),
                It.IsAny<bool>()))
            .ReturnsAsync(new CustomerServiceActionResult { Ok = true, Message = "ai" });

        CustomerServiceOpsService sut = new(
            db,
            new RenewalReminderOutboundService(http.Object, NullLogger<RenewalReminderOutboundService>.Instance),
            ai.Object,
            new Mock<ICustomerServiceAiWorkforceService>().Object,
            new Mock<ICustomerServiceAiCurriculumTrainingService>().Object,
            NullLogger<CustomerServiceOpsService>.Instance);

        CustomerServiceActionResult result = await sut.IngestTelegramUpdateAsync("suffixXX", 999001, "hello");
        Assert.True(result.Ok);
        CustomerServiceConversation conv = await db.CustomerServiceConversations.SingleAsync();
        Assert.Equal(CustomerServiceConversationStatus.Open, conv.Status);
        ai.Verify(a => a.HandleCustomerTurnAsync(
            It.IsAny<int>(),
            conv.Id,
            "hello",
            "mgr-1",
            It.IsAny<bool>(),
            It.IsAny<CancellationToken>(),
            It.IsAny<int?>(),
            It.IsAny<string?>(),
            It.IsAny<bool>(),
            It.IsAny<bool>(),
            It.IsAny<bool>()), Times.Once);
    }

    [Theory]
    [InlineData(7, 59, 8, 0, false)]
    [InlineData(8, 0, 8, 0, true)]
    [InlineData(8, 30, 8, 15, true)]
    [InlineData(17, 0, 18, 0, false)]
    public void IsDailySummaryDue_RespectsDamascusClock(
        int nowHour,
        int nowMinute,
        int targetHour,
        int targetMinute,
        bool expected)
    {
        DateTime now = new(2026, 10, 29, nowHour, nowMinute, 0);
        Assert.Equal(
            expected,
            CustomerServiceOpsService.IsDailySummaryDue(now, targetHour, targetMinute, lastSentLocalDate: null));
    }

    [Fact]
    public void IsDailySummaryDue_SkipsSameLocalDay()
    {
        DateTime now = new(2026, 10, 29, 20, 0, 0);
        Assert.False(CustomerServiceOpsService.IsDailySummaryDue(
            now,
            hourLocal: 8,
            minuteLocal: 0,
            lastSentLocalDate: now.Date));
    }

    [Fact]
    public async Task SaveDailySummarySchedule_PersistsEnabledAndTime()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "Co", ManagerUserId = "mgr-1" });
        await db.SaveChangesAsync();

        CustomerServiceOpsService sut = CreateSut(db);
        await sut.SaveDailySummaryScheduleAsync(1, enabled: true, hourLocal: 17, minuteLocal: 45);

        NetworkCustomerServiceSettings row = await db.NetworkCustomerServiceSettings.SingleAsync();
        Assert.True(row.DailySummaryEnabled);
        Assert.Equal(17, row.DailySummaryHourLocal);
        Assert.Equal(45, row.DailySummaryMinuteLocal);
    }

    private static CustomerServiceOpsService CreateSut(ApplicationDbContext db)
    {
        Mock<IHttpClientFactory> http = new();
        Mock<ICustomerServiceAiEmployeeService> ai = new();
        ai.Setup(a => a.IsEnabledForNetworkAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        return new CustomerServiceOpsService(
            db,
            new RenewalReminderOutboundService(http.Object, NullLogger<RenewalReminderOutboundService>.Instance),
            ai.Object,
            new Mock<ICustomerServiceAiWorkforceService>().Object,
            new Mock<ICustomerServiceAiCurriculumTrainingService>().Object,
            NullLogger<CustomerServiceOpsService>.Instance);
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
