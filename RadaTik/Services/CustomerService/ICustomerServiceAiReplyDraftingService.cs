using RadaTik.Models;

namespace RadaTik.Services.CustomerService;

/// <summary>صياغة رد موظف AI عبر LLM وتحليل JSON القرار.</summary>
public interface ICustomerServiceAiReplyDraftingService
{
    Task<CustomerServiceAiDecision> DraftAsync(
        NetworkCustomerServiceSettings settings,
        NetworkCustomerServiceAiAgent? agent,
        string knowledgeBlock,
        string apiKey,
        string contextCard,
        IReadOnlyList<(string Role, string Content)> history,
        string customerMessage,
        bool forStaffCopilot,
        CancellationToken ct = default);

    /// <summary>يفسّر محتوى LLM إلى قرار (يدعم سياج Markdown وJSON مضمّن).</summary>
    CustomerServiceAiDecision ParseDecision(string content);
}
