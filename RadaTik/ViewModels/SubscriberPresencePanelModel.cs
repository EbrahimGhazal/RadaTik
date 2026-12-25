using RadaTik.Services;

namespace RadaTik.ViewModels;

public sealed class SubscriberPresencePanelModel
{
    public required SubscriberActivitySummary Activity { get; init; }

    public required SubscriberPresenceFilter.ResolvedWindow Window { get; init; }

    /// <summary>رابط GET لنموذج الفلترة (نفس الصفحة مع query).</summary>
    public required string FormActionUrl { get; init; }

    public bool ShowOnlineBadges { get; init; } = true;

    public string Heading { get; init; } = "نشاط الحضور";
}
