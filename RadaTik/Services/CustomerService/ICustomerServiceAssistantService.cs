namespace RadaTik.Services.CustomerService;

public interface ICustomerServiceAssistantService
{
    Task<IReadOnlyList<CustomerServiceInboxItem>> ListInboxAsync(
        int networkId,
        string? statusFilter,
        CancellationToken ct = default);

    Task<int> CountWaitingHumanAsync(int networkId, CancellationToken ct = default);

    Task<CustomerServiceConversationDetail?> GetConversationAsync(
        int networkId,
        int conversationId,
        CancellationToken ct = default);

    Task<CustomerServiceActionResult> StartConversationAsync(
        int networkId,
        string createdByUserId,
        string? subject,
        string? contactPhoneOrUserName,
        string? openingNote,
        CancellationToken ct = default);

    Task<CustomerServiceActionResult> LinkClientAsync(
        int networkId,
        int conversationId,
        int clientId,
        string actorUserId,
        CancellationToken ct = default);

    Task<CustomerServiceActionResult> PostEmployeeMessageAsync(
        int networkId,
        int conversationId,
        string employeeUserId,
        string body,
        CancellationToken ct = default);

    Task<CustomerServiceActionResult> CreateMaintenanceTicketAsync(
        int networkId,
        int conversationId,
        string actorUserId,
        string? extraNote,
        CancellationToken ct = default);

    Task<CustomerServiceActionResult> CreateSpeedChangeTicketAsync(
        int networkId,
        int conversationId,
        string actorUserId,
        int requestedProfileId,
        string? reason,
        CancellationToken ct = default);

    Task<CustomerServiceActionResult> HandoffToHumanAsync(
        int networkId,
        int conversationId,
        string actorUserId,
        string? note,
        CancellationToken ct = default);

    Task<CustomerServiceActionResult> ResumeAssistantAsync(
        int networkId,
        int conversationId,
        string actorUserId,
        CancellationToken ct = default);

    Task<CustomerServiceActionResult> CloseConversationAsync(
        int networkId,
        int conversationId,
        string actorUserId,
        CancellationToken ct = default);

    /// <summary>يفتح أو يسترجع محادثة بوابة العميل (قناة داخلية مربوطة بالمشترك).</summary>
    Task<CustomerServiceActionResult> GetOrStartClientPortalConversationAsync(
        int clientId,
        string actorUserId,
        CancellationToken ct = default);

    /// <summary>رسالة واردة من المشترك عبر بوابة العميل → رد AI أو قواعد أو انتظار موظف.</summary>
    Task<CustomerServiceActionResult> PostClientPortalMessageAsync(
        int clientId,
        int conversationId,
        string actorUserId,
        string body,
        CancellationToken ct = default);

    /// <summary>
    /// إجراءات شفافية سريعة من بوابة العميل: diagnose | estimate | create_ticket | handoff
    /// </summary>
    Task<CustomerServiceActionResult> ApplyClientPortalAssistActionAsync(
        int clientId,
        int conversationId,
        string actorUserId,
        string action,
        CancellationToken ct = default);
}
