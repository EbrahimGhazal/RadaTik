using System.Security.Claims;
using RadaTik.Models;

namespace RadaTik.Services.Notifications;

public interface INotificationRequestDecisionService
{
    Task<NotificationAcceptRejectCapabilities> ResolveAcceptRejectCapabilitiesAsync(
        UserNotification notification,
        ClaimsPrincipal principal,
        CancellationToken ct = default);

    Task<IReadOnlyDictionary<int, NotificationAcceptRejectCapabilities>> ResolveManyAsync(
        IReadOnlyList<UserNotification> notifications,
        ClaimsPrincipal principal,
        CancellationToken ct = default);

    Task<NotificationRequestDecisionResult> AcceptAsync(
        UserNotification notification,
        ApplicationUser currentUser,
        ClaimsPrincipal principal,
        string? notes = null,
        CancellationToken ct = default);

    Task<NotificationRequestDecisionResult> RejectAsync(
        UserNotification notification,
        ApplicationUser currentUser,
        ClaimsPrincipal principal,
        string? notes = null,
        CancellationToken ct = default);
}
