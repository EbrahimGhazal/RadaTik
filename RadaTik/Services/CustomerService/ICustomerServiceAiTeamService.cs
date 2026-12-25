using RadaTik.Models;

namespace RadaTik.Services.CustomerService;

public enum SaveAiAgentResult
{
    Saved = 0,
    NotFound = 1,
    EntitlementRequired = 2
}

public sealed class CustomerServiceAiTeamSnapshot
{
    public IReadOnlyList<NetworkCustomerServiceAiAgent> Agents { get; init; } = [];
    public IReadOnlyList<NetworkCustomerServiceKnowledgeEntry> Knowledge { get; init; } = [];
    public CustomerServiceAiMetricsDaily? TodayMetrics { get; init; }
    public CustomerServiceAiKpiStrip Kpi { get; init; } = new();
}

public sealed class CustomerServiceAiKpiStrip
{
    public int AiRepliesToday { get; init; }
    public int HandoffsToday { get; init; }
    public int TicketsToday { get; init; }
    public int DraftsToday { get; init; }
    public int CopilotToday { get; init; }
    public int ReferralsToday { get; init; }

    /// <summary>تقدير نسبة الحل الذاتي: replies / (replies + handoffs) × 100.</summary>
    public int SelfServePercent { get; init; }
}

public interface ICustomerServiceAiTeamService
{
    Task EnsureSeededAsync(int selectedOrCompanyNetworkId, CancellationToken ct = default);

    Task<CustomerServiceAiTeamSnapshot> GetTeamSnapshotAsync(
        int selectedOrCompanyNetworkId,
        CancellationToken ct = default);

    /// <returns>
    /// Saved / NotFound / EntitlementRequired عند محاولة التفعيل دون اشتراك فعّال لدور AI.
    /// </returns>
    Task<SaveAiAgentResult> SaveAgentAsync(
        int selectedOrCompanyNetworkId,
        NetworkCustomerServiceAiAgent input,
        CancellationToken ct = default);

    Task SaveKnowledgeAsync(
        int selectedOrCompanyNetworkId,
        NetworkCustomerServiceKnowledgeEntry input,
        CancellationToken ct = default);

    Task DeleteKnowledgeAsync(
        int selectedOrCompanyNetworkId,
        int knowledgeId,
        CancellationToken ct = default);

    Task<NetworkCustomerServiceAiAgent?> ResolveAgentForIntentAsync(
        int companyNetworkId,
        CustomerServiceIntentCategory intent,
        CancellationToken ct = default);

    Task<NetworkCustomerServiceAiAgent?> GetEnabledAgentByIdAsync(
        int companyNetworkId,
        int agentId,
        CancellationToken ct = default);

    Task<NetworkCustomerServiceAiAgent?> ResolveEnabledAgentByRoleAsync(
        int companyNetworkId,
        CustomerServiceAiAgentRole role,
        CancellationToken ct = default);

    Task<string> BuildKnowledgeBlockAsync(
        int companyNetworkId,
        CustomerServiceAiAgentRole? role = null,
        CancellationToken ct = default);

    Task IncrementMetricAsync(
        int companyNetworkId,
        Action<CustomerServiceAiMetricsDaily> mutate,
        CancellationToken ct = default);
}
