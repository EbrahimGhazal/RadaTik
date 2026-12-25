using RadaTik.Models;

namespace RadaTik.Services.CustomerService;

/// <summary>بناء بطاقة سياق المحادثة وتحميل سجل الرسائل لموظف AI.</summary>
public interface ICustomerServiceAiContextLookupService
{
    Task<string> BuildContextCardAsync(CustomerServiceConversation conv, CancellationToken ct = default);

    Task<List<(string Role, string Content)>> LoadRecentHistoryAsync(
        int conversationId,
        CancellationToken ct = default);
}
