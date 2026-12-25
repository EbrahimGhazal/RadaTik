using RadaTik.Models;

namespace RadaTik.Services.CustomerService;

public sealed class CustomerServiceAiDeskThreadListItem
{
    public int Id { get; init; }
    public string? Subject { get; init; }
    public CustomerServiceDeskProcessMode Mode { get; init; }
    public DateTime UpdatedAtUtc { get; init; }
    public string? LastPreview { get; init; }
    public IReadOnlyList<string> ParticipantNames { get; init; } = [];
}

public sealed class CustomerServiceAiDeskThreadDetail
{
    public int Id { get; init; }
    public string? Subject { get; init; }
    public CustomerServiceDeskProcessMode Mode { get; init; }
    public CustomerServiceConversationStatus Status { get; init; }
    public DateTime CreatedAtUtc { get; init; }
    public DateTime UpdatedAtUtc { get; init; }
    public IReadOnlyList<CustomerServiceAiDeskParticipantInfo> Participants { get; init; } = [];
    public IReadOnlyList<CustomerServiceAiDeskMessageItem> Messages { get; init; } = [];
    public IReadOnlyList<CustomerServiceAiDeskArtifact> Artifacts { get; init; } = [];
}

public sealed class CustomerServiceAiDeskParticipantInfo
{
    public int AiAgentId { get; init; }
    public string DisplayName { get; init; } = "";
    public CustomerServiceAiAgentRole Role { get; init; }
    public int SortOrder { get; init; }
    public bool IsEnabled { get; init; }
}

public sealed class CustomerServiceAiDeskMessageItem
{
    public int Id { get; init; }
    public CustomerServiceMessageAuthor Author { get; init; }
    public string Body { get; init; } = "";
    public string? SuggestedAction { get; init; }
    public int? AiAgentId { get; init; }
    public string? AiAgentName { get; init; }
    public DateTime CreatedAtUtc { get; init; }
}

public sealed class CustomerServiceAiDeskArtifact
{
    public string Kind { get; init; } = "";
    public int Id { get; init; }
    public string Label { get; init; } = "";
}

public interface ICustomerServiceAiDeskService
{
    Task<IReadOnlyList<CustomerServiceAiDeskThreadListItem>> ListThreadsAsync(
        int selectedOrCompanyNetworkId,
        CancellationToken ct = default);

    Task<CustomerServiceAiDeskThreadDetail?> GetThreadAsync(
        int selectedOrCompanyNetworkId,
        int conversationId,
        CancellationToken ct = default);

    Task<CustomerServiceActionResult> StartThreadAsync(
        int selectedOrCompanyNetworkId,
        string actorUserId,
        IReadOnlyList<int> agentIds,
        CustomerServiceDeskProcessMode mode,
        string? subject,
        string firstMessage,
        CancellationToken ct = default);

    Task<CustomerServiceActionResult> SendAsync(
        int selectedOrCompanyNetworkId,
        int conversationId,
        string actorUserId,
        string body,
        IReadOnlyList<int>? agentIds,
        CustomerServiceDeskProcessMode? mode,
        CancellationToken ct = default);
}
