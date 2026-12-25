using Microsoft.EntityFrameworkCore;
using Moq;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services.CustomerService;
using RadaTik.Services.Documents;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class CustomerServiceAiReferAndReportTests
{
    [Fact]
    public void DefaultAllowedActions_IncludesReferPeer_ExceptInternalCopilot()
    {
        Assert.True(CustomerServiceIntentRouter.DefaultAllowedActions(CustomerServiceAiAgentRole.Reception)
            .HasFlag(CustomerServiceAiAllowedActions.ReferPeer));
        Assert.True(CustomerServiceIntentRouter.DefaultAllowedActions(CustomerServiceAiAgentRole.Faults)
            .HasFlag(CustomerServiceAiAllowedActions.ReferPeer));
        Assert.False(CustomerServiceIntentRouter.DefaultAllowedActions(CustomerServiceAiAgentRole.InternalCopilot)
            .HasFlag(CustomerServiceAiAllowedActions.ReferPeer));
    }

    [Theory]
    [InlineData("Faults", CustomerServiceAiAgentRole.Faults)]
    [InlineData("أعطال", CustomerServiceAiAgentRole.Faults)]
    [InlineData("سوشال", CustomerServiceAiAgentRole.SocialMedia)]
    [InlineData("مدير مبيعات", CustomerServiceAiAgentRole.SalesManager)]
    public void TryParseRole_MapsCommonLabels(string input, CustomerServiceAiAgentRole expected)
    {
        Assert.Equal(expected, CustomerServiceIntentRouter.TryParseRole(input));
    }

    [Fact]
    public void ReferPeer_FlagFilter_RequiresPermission()
    {
        CustomerServiceAiAllowedActions without = CustomerServiceAiAllowedActions.Reply | CustomerServiceAiAllowedActions.Handoff;
        CustomerServiceAiAllowedActions with = without | CustomerServiceAiAllowedActions.ReferPeer;
        Assert.False(without.HasFlag(CustomerServiceAiAllowedActions.ReferPeer));
        Assert.True(with.HasFlag(CustomerServiceAiAllowedActions.ReferPeer));
    }

    [Fact]
    public void DefaultRolePrompt_IncludesExpertiseAddon()
    {
        string prompt = CustomerServiceIntentRouter.DefaultRolePrompt(CustomerServiceAiAgentRole.Faults);
        Assert.Contains("تقنية الأعطال", prompt, StringComparison.Ordinal);
        Assert.Contains("بروتوكول فريق AI", CustomerServiceTeamPlaybook.CollaborationProtocol, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BuildReport_ShowsDepartmentAndEmployeeNames()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "شبكة الاختبار" });
        db.NetworkCustomerServiceAiAgents.Add(new NetworkCustomerServiceAiAgent
        {
            Id = 10,
            NetworkId = 1,
            Role = CustomerServiceAiAgentRole.Faults,
            DisplayName = "فني النور",
            IsEnabled = true,
            AllowedActions = CustomerServiceIntentRouter.DefaultAllowedActions(CustomerServiceAiAgentRole.Faults),
            SortOrder = 1,
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        });
        db.CustomerServiceConversations.Add(new CustomerServiceConversation
        {
            Id = 100,
            NetworkId = 1,
            CreatedByUserId = "u1",
            Status = CustomerServiceConversationStatus.Open,
            IntentCategory = CustomerServiceIntentCategory.Outage,
            CreatedAtUtc = DateTime.UtcNow.AddHours(-2),
            UpdatedAtUtc = DateTime.UtcNow.AddHours(-1)
        });
        db.CustomerServiceMessages.Add(new CustomerServiceMessage
        {
            ConversationId = 100,
            Author = CustomerServiceMessageAuthor.Assistant,
            Body = "تم التشخيص",
            SuggestedAction = "none",
            AiAgentId = 10,
            CreatedAtUtc = DateTime.UtcNow.AddHours(-1)
        });
        await db.SaveChangesAsync();

        Mock<ICustomerServiceAiTeamService> team = new();
        team.Setup(t => t.EnsureSeededAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        Mock<ICompanyDocumentAppearanceService> docs = new();
        docs.Setup(d => d.GetChromeAsync(
                It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CompanyDocumentChrome
            {
                CompanyNetworkId = 1,
                CompanyName = "شبكة الاختبار",
                DocumentTitle = "تقرير فريق موظفي AI"
            });

        CustomerServiceAiReportService sut = new(db, team.Object, docs.Object);
        CustomerServiceAiTeamReport report = await sut.BuildAsync(
            1, DateTime.Today.AddDays(-1), DateTime.Today);

        Assert.Equal("شبكة الاختبار", report.CompanyName);
        CustomerServiceAiAgentReportRow row = Assert.Single(report.Departments);
        Assert.Equal("الأعطال", row.DepartmentName);
        Assert.Equal("فني النور", row.EmployeeName);
        Assert.Equal(1, row.Replies);
        Assert.Equal(1, report.TotalReplies);
    }

    private static ApplicationDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase("ai-report-" + Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
