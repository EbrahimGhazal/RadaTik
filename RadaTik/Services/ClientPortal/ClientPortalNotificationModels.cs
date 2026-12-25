using RadaTik.Models;

namespace RadaTik.Services.ClientPortal;

/// <summary>هدف تنقّل بعد فتح إشعار بوابة العميل (يُبنى الرابط في المتحكم).</summary>
public sealed class ClientPortalNotificationTarget
{
    public required string Action { get; init; }
    public int? Id { get; init; }
}

public sealed class ClientPortalNotificationOpenResult
{
    public required UserNotification Notification { get; init; }
    public required ClientPortalNotificationTarget Target { get; init; }
}
