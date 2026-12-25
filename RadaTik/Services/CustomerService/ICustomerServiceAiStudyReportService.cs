using RadaTik.Models;

namespace RadaTik.Services.CustomerService;

public sealed class CreateStudyReportCommand
{
    public int NetworkId { get; init; }
    public int? AiAgentId { get; init; }
    public int? ConversationId { get; init; }
    public AiStudyReportPeriod Period { get; init; } = AiStudyReportPeriod.Daily;
    public string? TitleOverride { get; init; }
    public string? SummaryOverride { get; init; }
}

public interface ICustomerServiceAiStudyReportService
{
    Task<CustomerServiceAiStudyReport> CreateFromOperationalDataAsync(
        CreateStudyReportCommand command,
        CancellationToken ct = default);

    /// <summary>
    /// يضمن وجود تقرير شهري للفترة من أول الشهر الحالي حتى الآن؛ يُنشئه إن لم يوجد.
    /// </summary>
    Task<CustomerServiceAiStudyReport> EnsureMonthToDateAsync(
        int selectedOrCompanyNetworkId,
        CancellationToken ct = default);

    Task<IReadOnlyList<CustomerServiceAiStudyReport>> ListAsync(
        int selectedOrCompanyNetworkId,
        int take = 40,
        CancellationToken ct = default);

    Task<CustomerServiceAiStudyReport?> GetAsync(
        int selectedOrCompanyNetworkId,
        int reportId,
        CancellationToken ct = default);
}
