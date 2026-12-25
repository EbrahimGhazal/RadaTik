namespace RadaTik.Services.CustomerService;

public sealed class AiCurriculumTrainingResult
{
    public bool Ok { get; init; }
    public string Message { get; init; } = string.Empty;
    public int KnowledgeSeeded { get; init; }
    public int ThreadsStarted { get; init; }
    public IReadOnlyList<int> ConversationIds { get; init; } = [];
}

public interface ICustomerServiceAiCurriculumTrainingService
{
    /// <summary>
    /// يزرع معرفة دورات اليوم ويشغّل تمارين مكتب المدير للأدوار المختصة (مرة واحدة يومياً لكل شركة إن لم تُطلب إعادة).
    /// </summary>
    Task<AiCurriculumTrainingResult> RunTodayAsync(
        int selectedOrCompanyNetworkId,
        string actorUserId,
        bool force = false,
        CancellationToken ct = default);

    Task<int> RunTodayForAllCompaniesAsync(bool force = false, CancellationToken ct = default);
}
