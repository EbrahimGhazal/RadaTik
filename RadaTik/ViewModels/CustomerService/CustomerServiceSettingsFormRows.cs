using RadaTik.Models;

namespace RadaTik.ViewModels.CustomerService;

public sealed class AiAgentSettingsRow
{
    public int Id { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public AiEmployeeGender Gender { get; set; } = AiEmployeeGender.Female;
    public bool IsEnabled { get; set; }
    public string? SystemPromptOverride { get; set; }
    public int SortOrder { get; set; }
    public bool AllowReply { get; set; }
    public bool AllowCreateTicket { get; set; }
    public bool AllowHandoff { get; set; }
    public bool AllowCreateSocialPost { get; set; }
    public bool AllowReferPeer { get; set; }
    public bool AllowPublishTechnicalReport { get; set; }
    public bool AllowPublishStudyReport { get; set; }
    public bool AllowDraftMikroTikScript { get; set; }
    public bool AllowReviewMikroTikScript { get; set; }
}

public sealed class KnowledgeSettingsRow
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public string? Tags { get; set; }
    public bool IsEnabled { get; set; } = true;
    public int SortOrder { get; set; }
}

public sealed class NewKnowledgeSettingsRow
{
    public string? Title { get; set; }
    public string? Body { get; set; }
    public string? Tags { get; set; }
    public bool IsEnabled { get; set; } = true;
}
