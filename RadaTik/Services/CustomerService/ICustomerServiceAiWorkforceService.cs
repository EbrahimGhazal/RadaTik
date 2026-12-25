using RadaTik.Models;

namespace RadaTik.Services.CustomerService;

public sealed class AiWorkforceAgentStatus
{
    public int AgentId { get; init; }
    public string DisplayName { get; init; } = string.Empty;
    public CustomerServiceAiAgentRole Role { get; init; }
    public CustomerServiceAiDepartment Department { get; init; }
    public bool IsEnabled { get; init; }
    public bool IsLead { get; init; }
    public AiDutySlot CurrentSlot { get; init; } = null!;
    public int RepliesToday { get; init; }
    public bool SlackAlertedToday { get; init; }
}

public sealed class AiWorkforceDashboard
{
    public AiDutyDayRoster Roster { get; init; } = null!;
    public AiDutySlot CurrentSlot { get; init; } = null!;
    public IReadOnlyList<AiWorkforceAgentStatus> Agents { get; init; } = [];
    public IReadOnlyList<CustomerServiceAiSlackAlert> SlackAlertsToday { get; init; } = [];
    public IReadOnlyList<CustomerServiceAiWorkReport> RecentReports { get; init; } = [];
    public bool SoftScheduleNote { get; init; } = true;
}

public sealed class AiWorkReportResult
{
    public CustomerServiceAiWorkReport Saved { get; init; } = null!;
    public CustomerServiceAiTeamReport? TeamReport { get; init; }
    public CustomerServiceAiAgentHubReport? AgentReport { get; init; }
    public AiDutyDayRoster RosterSample { get; init; } = null!;
    public string ScheduleSummaryArabic { get; init; } = string.Empty;
}

public interface ICustomerServiceAiWorkforceService
{
    Task<AiWorkforceDashboard> GetDashboardAsync(
        int selectedOrCompanyNetworkId,
        CancellationToken ct = default);

    Task<int> DetectAndNotifySlackAsync(
        int selectedOrCompanyNetworkId,
        CancellationToken ct = default);

    Task<int> DetectAndNotifySlackForAllCompaniesAsync(CancellationToken ct = default);

    Task<AiWorkReportResult> CreateWorkReportAsync(
        int selectedOrCompanyNetworkId,
        AiWorkReportPeriod period,
        int? aiAgentId,
        string? actorUserId,
        CancellationToken ct = default);

    Task<CustomerServiceAiWorkReport?> GetWorkReportAsync(
        int selectedOrCompanyNetworkId,
        int reportId,
        CancellationToken ct = default);

    string CurrentSoftPromptHint(NetworkCustomerServiceSettings? settings);
}
