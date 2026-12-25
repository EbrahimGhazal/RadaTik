using RadaTik.Models;

namespace RadaTik.Services.CustomerService;

public sealed class CreateTechnicalReportCommand
{
    public int NetworkId { get; init; }
    public int? AiAgentId { get; init; }
    public int? ConversationId { get; init; }
    public AiTechnicalReportPeriod Period { get; init; } = AiTechnicalReportPeriod.Daily;
    public string? TitleOverride { get; init; }
    public string? SummaryOverride { get; init; }
}

public interface ICustomerServiceAiTechnicalReportService
{
    Task<CustomerServiceAiTechnicalReport> CreateFromLiveTrafficAsync(
        CreateTechnicalReportCommand command,
        CancellationToken ct = default);

    Task<IReadOnlyList<CustomerServiceAiTechnicalReport>> ListAsync(
        int selectedOrCompanyNetworkId,
        int take = 40,
        CancellationToken ct = default);

    Task<CustomerServiceAiTechnicalReport?> GetAsync(
        int selectedOrCompanyNetworkId,
        int reportId,
        CancellationToken ct = default);
}
