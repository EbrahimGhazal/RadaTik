using RadaTik.Helpers;
using RadaTik.Models;

namespace RadaTik.Services.Notifications;

public sealed class UserNotificationInboxQuery
{
    public required string UserId { get; init; }
    public bool UnreadOnly { get; init; } = true;
    public string? Sort { get; init; }
    public int? Type { get; init; }
}

public sealed class UserNotificationInboxPageData
{
    public IReadOnlyList<NotificationTypeChoice> TypeChoices { get; init; } = [];
    public IReadOnlyList<UserNotification> Rows { get; init; } = [];
    public int FilteredCount { get; init; }
    public string NormalizedSort { get; init; } = "newest";
    public bool HasTypeFilter { get; init; }
    public NotificationType? TypeFilter { get; init; }

    /// <summary>قيمة type في واجهة التصفية (قد تكون مجموعة شام كاش).</summary>
    public int? ActiveTypeValue { get; init; }

    public string? ActiveTypeLabel { get; init; }
}

public sealed class UserNotificationMutationResult
{
    public int AffectedCount { get; init; }
    public string? TypeLabel { get; init; }
    public bool NotFound { get; init; }
}
