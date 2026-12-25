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

public sealed class CustomerServiceAiTeamServiceTests
{
    [Theory]
    [InlineData("ما في نت من الصبح", CustomerServiceIntentCategory.Outage, CustomerServiceAiAgentRole.Faults)]
    [InlineData("بدي اجدد الاشتراك", CustomerServiceIntentCategory.Renewal, CustomerServiceAiAgentRole.Subscriptions)]
    [InlineData("وين نقطة التحصيل", CustomerServiceIntentCategory.Collection, CustomerServiceAiAgentRole.Collection)]
    [InlineData("حولني لموظف بشري", CustomerServiceIntentCategory.Handoff, CustomerServiceAiAgentRole.Reception)]
    [InlineData("بدي المحاسب يشوف الفاتورة", CustomerServiceIntentCategory.Accounting, CustomerServiceAiAgentRole.Accountant)]
    [InlineData("مشكلة في بصمة الدوام", CustomerServiceIntentCategory.Attendance, CustomerServiceAiAgentRole.Attendance)]
    [InlineData("كم راوتر بالمستودع", CustomerServiceIntentCategory.Warehouse, CustomerServiceAiAgentRole.Warehouse)]
    [InlineData("عرض سعر من المبيعات", CustomerServiceIntentCategory.Sales, CustomerServiceAiAgentRole.SalesManager)]
    [InlineData("طلب شراء اجهزة", CustomerServiceIntentCategory.Purchasing, CustomerServiceAiAgentRole.PurchasingManager)]
    [InlineData("رد على تعليق فيسبوك", CustomerServiceIntentCategory.SocialMedia, CustomerServiceAiAgentRole.SocialMedia)]
    [InlineData("حملة اعلانات ممولة", CustomerServiceIntentCategory.Advertising, CustomerServiceAiAgentRole.Advertising)]
    [InlineData("في باج بالتطوير", CustomerServiceIntentCategory.Development, CustomerServiceAiAgentRole.Development)]
    public void IntentRouter_MapsTextToRole(
        string text,
        CustomerServiceIntentCategory expectedIntent,
        CustomerServiceAiAgentRole expectedRole)
    {
        CustomerServiceIntentCategory intent = CustomerServiceIntentRouter.Detect(text);
        Assert.Equal(expectedIntent, intent);
        Assert.Equal(expectedRole, CustomerServiceIntentRouter.RoleFor(intent));
    }

    [Fact]
    public void RoleBrief_HasExplanationAndTasks_ForEveryRole()
    {
        foreach (CustomerServiceAiAgentRole role in Enum.GetValues<CustomerServiceAiAgentRole>())
        {
            string explain = CustomerServiceIntentRouter.RoleExplanationArabic(role);
            IReadOnlyList<string> tasks = CustomerServiceIntentRouter.RoleTasksArabic(role);
            string prompt = CustomerServiceIntentRouter.DefaultRolePrompt(role);

            Assert.False(string.IsNullOrWhiteSpace(explain));
            Assert.NotEmpty(tasks);
            Assert.Contains(tasks[0], prompt, StringComparison.Ordinal);
            Assert.Contains("مهامك الأساسية", prompt, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task EnsureSeeded_CreatesAllRoles_WithReceptionFromLegacyName()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "Co" });
        db.NetworkCustomerServiceSettings.Add(new NetworkCustomerServiceSettings
        {
            NetworkId = 1,
            AiDisplayName = "نورا",
            AiGender = AiEmployeeGender.Female,
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        CustomerServiceAiTeamService sut = new(db);
        await sut.EnsureSeededAsync(1);

        List<NetworkCustomerServiceAiAgent> agents = await db.NetworkCustomerServiceAiAgents
            .Where(a => a.NetworkId == 1)
            .OrderBy(a => a.SortOrder)
            .ToListAsync();

        Assert.Equal(Enum.GetValues<CustomerServiceAiAgentRole>().Length, agents.Count);
        NetworkCustomerServiceAiAgent reception = agents.Single(a => a.Role == CustomerServiceAiAgentRole.Reception);
        Assert.Equal("مايا AI", reception.DisplayName);
        Assert.True(reception.IsEnabled);
        Assert.Contains(agents, a => a.Role == CustomerServiceAiAgentRole.Faults && a.IsEnabled);
        Assert.Contains(agents, a => a.Role == CustomerServiceAiAgentRole.InternalCopilot);
        Assert.Contains(agents, a => a.Role == CustomerServiceAiAgentRole.Accountant && !a.IsEnabled);
        Assert.Contains(agents, a => a.Role == CustomerServiceAiAgentRole.Development && !a.IsEnabled);
    }

    [Fact]
    public async Task EnsureSeeded_AddsMissingNewRoles_WhenLegacyFiveExist()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "Co" });
        db.NetworkCustomerServiceAiAgents.Add(new NetworkCustomerServiceAiAgent
        {
            NetworkId = 1,
            Role = CustomerServiceAiAgentRole.Reception,
            DisplayName = "قديم",
            IsEnabled = true,
            AllowedActions = CustomerServiceAiAllowedActions.AllCustomerFacing,
            SortOrder = 0,
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        CustomerServiceAiTeamService sut = new(db);
        await sut.EnsureSeededAsync(1);

        Assert.Equal(
            Enum.GetValues<CustomerServiceAiAgentRole>().Length,
            await db.NetworkCustomerServiceAiAgents.CountAsync(a => a.NetworkId == 1));
        Assert.Contains(
            await db.NetworkCustomerServiceAiAgents.Where(a => a.NetworkId == 1).ToListAsync(),
            a => a.Role == CustomerServiceAiAgentRole.SalesStaff);
    }

    [Fact]
    public async Task ResolveAgentForIntent_UsesFaultsWhenEnabled_FallsBackToReception()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "Co" });
        await db.SaveChangesAsync();

        CustomerServiceAiTeamService sut = new(db);
        await sut.EnsureSeededAsync(1);

        NetworkCustomerServiceAiAgent? faults = await sut.ResolveAgentForIntentAsync(
            1, CustomerServiceIntentCategory.Outage);
        Assert.NotNull(faults);
        Assert.Equal(CustomerServiceAiAgentRole.Faults, faults!.Role);

        NetworkCustomerServiceAiAgent faultsRow = await db.NetworkCustomerServiceAiAgents
            .SingleAsync(a => a.NetworkId == 1 && a.Role == CustomerServiceAiAgentRole.Faults);
        faultsRow.IsEnabled = false;
        await db.SaveChangesAsync();

        NetworkCustomerServiceAiAgent? fallback = await sut.ResolveAgentForIntentAsync(
            1, CustomerServiceIntentCategory.Outage);
        Assert.NotNull(fallback);
        Assert.Equal(CustomerServiceAiAgentRole.Reception, fallback!.Role);
    }

    [Fact]
    public async Task BuildKnowledgeBlock_IncludesEnabledEntriesOnly()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "Co" });
        db.NetworkCustomerServiceKnowledgeEntries.AddRange(
            new NetworkCustomerServiceKnowledgeEntry
            {
                NetworkId = 1,
                Title = "نقاط التحصيل",
                Body = "المكتب الرئيسي شارع الثورة",
                IsEnabled = true,
                CreatedAtUtc = DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow
            },
            new NetworkCustomerServiceKnowledgeEntry
            {
                NetworkId = 1,
                Title = "مخفي",
                Body = "لا يظهر",
                IsEnabled = false,
                CreatedAtUtc = DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow
            });
        await db.SaveChangesAsync();

        CustomerServiceAiTeamService sut = new(db);
        string block = await sut.BuildKnowledgeBlockAsync(1);

        Assert.Contains("نقاط التحصيل", block);
        Assert.Contains("المكتب الرئيسي", block);
        Assert.DoesNotContain("مخفي", block);
    }

    [Fact]
    public async Task Handoff_PersistsSummaryOnConversation()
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
        db.CustomerServiceConversations.Add(new CustomerServiceConversation
        {
            Id = 5,
            NetworkId = 1,
            CreatedByUserId = "mgr-1",
            Status = CustomerServiceConversationStatus.Open,
            Subject = "عطل",
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        Mock<IClientListQueryService> live = new();
        Mock<IRequestNotificationService> notifications = new();
        Mock<ICustomerServiceAiEmployeeService> ai = new();
        ai.Setup(a => a.IsEnabledForNetworkAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        Mock<ICustomerServiceTransparencyService> transparency = new();
        Mock<ISubscriberFaultDiagnosisService> fault = new();

        CustomerServiceAssistantService assistant = new(
            db,
            live.Object,
            notifications.Object,
            ai.Object,
            transparency.Object,
            fault.Object,
            NullLogger<CustomerServiceAssistantService>.Instance);

        CustomerServiceActionResult result = await assistant.HandoffToHumanAsync(
            1, 5, "mgr-1", "العميل غاضب — انقطاع منذ أمس", CancellationToken.None);

        Assert.True(result.Ok);
        CustomerServiceConversation conv = await db.CustomerServiceConversations.SingleAsync();
        Assert.Equal(CustomerServiceConversationStatus.WaitingHuman, conv.Status);
        Assert.Contains("غاضب", conv.HandoffSummary);
        Assert.NotNull(result.Detail?.HandoffSummary);
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
