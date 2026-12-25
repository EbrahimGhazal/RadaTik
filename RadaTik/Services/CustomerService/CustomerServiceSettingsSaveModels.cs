using RadaTik.ViewModels.CustomerService;

namespace RadaTik.Services.CustomerService;

public sealed class CustomerServiceSettingsSaveResult
{
    public int AgentsSaved { get; init; }
    public int AgentsFailed { get; init; }
    public int AgentsEntitlementFailed { get; init; }
    public int KnowledgeSaved { get; init; }
    public bool AddedKnowledge { get; init; }

    public string SuccessMessage
    {
        get
        {
            var parts = new List<string> { "تم حفظ كل الإعدادات" };
            if (AgentsSaved > 0)
            {
                parts.Add($"{AgentsSaved} دور");
            }

            if (KnowledgeSaved > 0)
            {
                parts.Add($"{KnowledgeSaved} بند معرفة");
            }

            if (AddedKnowledge)
            {
                parts.Add("بند جديد");
            }

            return parts.Count == 1
                ? parts[0] + "."
                : parts[0] + " (" + string.Join(" · ", parts.Skip(1)) + ").";
        }
    }

    public string? ErrorMessage =>
        AgentsFailed <= 0
            ? null
            : AgentsEntitlementFailed > 0
                ? $"حُفظت الإعدادات، لكن تعذّر تفعيل {AgentsEntitlementFailed} من أدوار AI لعدم وجود اشتراك فعّال. اطلب الاشتراك من خدمات الشركة ثم أعد التفعيل."
                : $"حُفظت الإعدادات، لكن تعذّر حفظ {AgentsFailed} من أدوار الفريق. حدّث الصفحة وحاول مجدداً.";
}

public sealed class CustomerServiceSettingsFormPayload
{
    public required IReadOnlyList<AiAgentSettingsRow> Agents { get; init; }
    public required IReadOnlyList<KnowledgeSettingsRow> Knowledge { get; init; }
    public NewKnowledgeSettingsRow? NewKnowledge { get; init; }
}
