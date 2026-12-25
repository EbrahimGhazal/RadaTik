using RadaTik.Models;

namespace RadaTik.Services.CustomerService;

public sealed class CustomerServiceInboxItem
{
    public int Id { get; init; }
    public CustomerServiceConversationStatus Status { get; init; }
    public string? Subject { get; init; }
    public string? ContactPhone { get; init; }
    public int? ClientId { get; init; }
    public string? ClientName { get; init; }
    public string? ClientUserName { get; init; }
    public DateTime UpdatedAtUtc { get; init; }
    public string? LastMessagePreview { get; init; }
    public int? LinkedMaintenanceRequestId { get; init; }
    public int? LinkedSpeedChangeRequestId { get; init; }
    public CustomerServiceChannel Channel { get; init; }
    public bool IsProactive { get; init; }
    public string? ActiveAiAgentName { get; init; }
    public CustomerServiceIntentCategory? IntentCategory { get; init; }
}

public sealed class CustomerServiceConversationDetail
{
    public int Id { get; init; }
    public CustomerServiceConversationStatus Status { get; init; }
    public string? Subject { get; init; }
    public string? ContactPhone { get; init; }
    public int NetworkId { get; init; }
    public int? ClientId { get; init; }
    public string? ClientName { get; init; }
    public string? ClientUserName { get; init; }
    public string? ClientPhone { get; init; }
    public string? ClientTelegramChatId { get; init; }
    public bool? ClientIsActive { get; init; }
    public int? ClientProfileId { get; init; }
    public string? ClientProfileName { get; init; }
    public DateTime? AccountExpirationDate { get; init; }
    public DateTime? LastSeenOnlineUtc { get; init; }
    public bool? IsConnected { get; init; }
    public bool LiveReady { get; init; }
    public string? OfflineLabel { get; init; }
    public int? LinkedMaintenanceRequestId { get; init; }
    public string? LinkedMaintenanceStatus { get; init; }
    public int? LinkedSpeedChangeRequestId { get; init; }
    public string? LinkedSpeedChangeStatus { get; init; }
    public CustomerServiceChannel Channel { get; init; }
    public string? ExternalThreadId { get; init; }
    public bool IsProactive { get; init; }
    public int? ActiveAiAgentId { get; init; }
    public string? ActiveAiAgentName { get; init; }
    public string? ActiveAiAgentRoleLabel { get; init; }
    public CustomerServiceIntentCategory? IntentCategory { get; init; }
    public string? IntentLabel { get; init; }
    public CustomerServicePriority Priority { get; init; }
    public string? HandoffSummary { get; init; }
    public bool CanSendTelegram { get; init; }
    public bool CanSendWhatsApp { get; init; }
    public bool VoiceChatEnabled { get; init; }
    public IReadOnlyList<CustomerServiceProfileOption> AvailableProfiles { get; init; } = [];
    public IReadOnlyList<CustomerServiceMessageItem> Messages { get; init; } = [];
    public IReadOnlyList<CustomerServiceClientMatch> AmbiguousMatches { get; init; } = [];
    public CustomerServiceTransparencyBrief? Transparency { get; init; }
}

public sealed class CustomerServiceDailySummary
{
    public int WaitingHuman { get; init; }
    public int OpenConversations { get; init; }
    public int ProactiveToday { get; init; }
    public int ClosedToday { get; init; }
    public int PendingMaintenance { get; init; }
    public int PendingSpeedChange { get; init; }
    public string TextArabic { get; init; } = string.Empty;
}

public sealed class CustomerServiceProfileOption
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public decimal Price { get; init; }
}

public sealed class CustomerServiceMessageItem
{
    public int Id { get; init; }
    public CustomerServiceMessageAuthor Author { get; init; }
    public string Body { get; init; } = string.Empty;
    public string? SuggestedAction { get; init; }
    public DateTime CreatedAtUtc { get; init; }
    public string? AiAgentName { get; init; }
    public bool IsDraft { get; init; }
}

public sealed class CustomerServiceClientMatch
{
    public int Id { get; init; }
    public string? Name { get; init; }
    public string? UserName { get; init; }
    public string? PhoneNumber { get; init; }
}

public sealed class CustomerServiceActionResult
{
    public bool Ok { get; init; }
    public string Message { get; init; } = string.Empty;
    public int? ConversationId { get; init; }
    public int? MaintenanceRequestId { get; init; }
    public CustomerServiceConversationDetail? Detail { get; init; }
}
