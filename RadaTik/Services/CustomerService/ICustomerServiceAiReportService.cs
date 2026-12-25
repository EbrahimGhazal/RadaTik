using RadaTik.Models;
using RadaTik.Services.Documents;

namespace RadaTik.Services.CustomerService;

public sealed class CustomerServiceAiAgentReportRow
{
    public required string DepartmentName { get; init; }
    public required string EmployeeName { get; init; }
    public CustomerServiceAiAgentRole Role { get; init; }
    public int AgentId { get; init; }
    public bool IsEnabled { get; init; }
    public int Replies { get; init; }
    public int HumanHandoffs { get; init; }
    public int Tickets { get; init; }
    public int SocialPosts { get; init; }
    public int ReferralsOut { get; init; }
    public int ReferralsIn { get; init; }
    public IReadOnlyList<string> TopIntents { get; init; } = [];
}

public sealed class CustomerServiceAiTeamReport
{
    public required string CompanyName { get; init; }
    public int CompanyNetworkId { get; init; }
    public DateTime FromUtc { get; init; }
    public DateTime ToUtcExclusive { get; init; }
    public DateTime GeneratedAtLocal { get; init; }
    public CompanyDocumentChrome? Chrome { get; init; }

    public int TotalReplies { get; init; }
    public int TotalHandoffs { get; init; }
    public int TotalTickets { get; init; }
    public int TotalSocialPosts { get; init; }
    public int TotalReferrals { get; init; }
    public int SelfServePercent { get; init; }
    public string? TopDepartment { get; init; }
    public string? TopEmployee { get; init; }

    public IReadOnlyList<CustomerServiceAiAgentReportRow> Departments { get; init; } = [];
}

public sealed class CustomerServiceAiAgentConversationItem
{
    public int ConversationId { get; init; }
    public string? Subject { get; init; }
    public string? ContactPhone { get; init; }
    public CustomerServiceConversationStatus Status { get; init; }
    public CustomerServiceIntentCategory? Intent { get; init; }
    public DateTime LastActivityUtc { get; init; }
    public int MessageCountInPeriod { get; init; }
}

public sealed class CustomerServiceAiAgentHubReport
{
    public required string CompanyName { get; init; }
    public int CompanyNetworkId { get; init; }
    public DateTime FromUtc { get; init; }
    public DateTime ToUtcExclusive { get; init; }
    public DateTime GeneratedAtLocal { get; init; }
    public CompanyDocumentChrome? Chrome { get; init; }
    public required CustomerServiceAiAgentReportRow Agent { get; init; }
    public IReadOnlyList<string> RoleTasks { get; init; } = [];
    public IReadOnlyList<CustomerServiceAiAgentConversationItem> RecentConversations { get; init; } = [];
    public int SelfServePercent { get; init; }
}

public interface ICustomerServiceAiReportService
{
    Task<CustomerServiceAiTeamReport> BuildAsync(
        int selectedOrCompanyNetworkId,
        DateTime fromDateInclusiveLocal,
        DateTime toDateInclusiveLocal,
        CancellationToken ct = default);

    Task<CustomerServiceAiAgentHubReport?> GetAgentReportAsync(
        int selectedOrCompanyNetworkId,
        int agentId,
        DateTime fromDateInclusiveLocal,
        DateTime toDateInclusiveLocal,
        CancellationToken ct = default);
}
