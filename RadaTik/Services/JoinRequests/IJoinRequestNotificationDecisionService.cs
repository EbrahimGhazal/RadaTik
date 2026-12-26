using System.Security.Claims;
using RadaTik.Models;
using RadaTik.Services.Notifications;

namespace RadaTik.Services.JoinRequests;

public interface IJoinRequestNotificationDecisionService
{
    Task<NotificationAcceptRejectCapabilities> ResolveAsync(
        UserNotification notification,
        ApplicationUser? currentUser,
        ClaimsPrincipal principal,
        CancellationToken ct = default);

    Task<IReadOnlyDictionary<int, NotificationAcceptRejectCapabilities>> ResolveManyAsync(
        IReadOnlyList<UserNotification> notifications,
        ApplicationUser? currentUser,
        ClaimsPrincipal principal,
        CancellationToken ct = default);

    Task<NotificationRequestDecisionResult> AcceptAsync(
        UserNotification notification,
        ApplicationUser currentUser,
        ClaimsPrincipal principal,
        string? notes,
        CancellationToken ct = default);

    Task<NotificationRequestDecisionResult> RejectAsync(
        UserNotification notification,
        ApplicationUser currentUser,
        ClaimsPrincipal principal,
        string? notes,
        CancellationToken ct = default);
}
