using RadaTik.Models;

namespace RadaTik.Services.CustomerService;

public sealed class CreateMikroTikScriptRequestCommand
{
    public int NetworkId { get; init; }
    public int? ConversationId { get; init; }
    public int? AiAgentId { get; init; }
    public string BoardModel { get; init; } = string.Empty;
    public byte RouterOsMajor { get; init; } = 7;
    public string RequestTitle { get; init; } = string.Empty;
    public string RequestDetail { get; init; } = string.Empty;
    public string? Assumptions { get; init; }
}

public sealed class SaveMikroTikLeadDraftCommand
{
    public int NetworkId { get; init; }
    public int? DraftId { get; init; }
    public int? ConversationId { get; init; }
    public int? AiAgentId { get; init; }
    public string BoardModel { get; init; } = string.Empty;
    public byte RouterOsMajor { get; init; } = 7;
    public string RequestTitle { get; init; } = string.Empty;
    public string RequestDetail { get; init; } = string.Empty;
    public string? Assumptions { get; init; }
    public string ScriptBody { get; init; } = string.Empty;
    public string? ExtraWarnings { get; init; }
}

public sealed class ReviewMikroTikScriptCommand
{
    public int NetworkId { get; init; }
    public int DraftId { get; init; }
    public int? AiAgentId { get; init; }
    public string Verdict { get; init; } = "needs_changes";
    public string? ReviewNotes { get; init; }
}

public sealed class MikroTikScriptFieldGateResult
{
    public bool IsComplete { get; init; }
    public string? MissingHintArabic { get; init; }
}

public interface ICustomerServiceMikroTikScriptService
{
    const int MinRequestDetailLength = 40;
    const int MaxRequestDetailWords = 500;

    MikroTikScriptFieldGateResult ValidateIntakeFields(
        string? boardModel,
        byte? routerOsMajor,
        string? requestDetail);

    Task<CustomerServiceMikroTikScriptDraft> CreateRequestAsync(
        CreateMikroTikScriptRequestCommand command,
        CancellationToken ct = default);

    Task<CustomerServiceMikroTikScriptDraft> SaveLeadDraftAsync(
        SaveMikroTikLeadDraftCommand command,
        CancellationToken ct = default);

    Task<CustomerServiceMikroTikScriptDraft> ApplyReviewAsync(
        ReviewMikroTikScriptCommand command,
        CancellationToken ct = default);

    Task<CustomerServiceMikroTikScriptDraft?> AcknowledgeAsync(
        int selectedOrCompanyNetworkId,
        int draftId,
        string userId,
        CancellationToken ct = default);

    Task<CustomerServiceMikroTikScriptDraft?> MarkCopiedAsync(
        int selectedOrCompanyNetworkId,
        int draftId,
        CancellationToken ct = default);

    Task<IReadOnlyList<CustomerServiceMikroTikScriptDraft>> ListAsync(
        int selectedOrCompanyNetworkId,
        int take = 40,
        CancellationToken ct = default);

    Task<CustomerServiceMikroTikScriptDraft?> GetAsync(
        int selectedOrCompanyNetworkId,
        int draftId,
        CancellationToken ct = default);

    Task<CustomerServiceMikroTikScriptDraft?> FindOpenDraftForConversationAsync(
        int companyNetworkId,
        int conversationId,
        CancellationToken ct = default);
}
