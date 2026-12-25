using RadaTik.Models;

namespace RadaTik.Services.Notifications;

public interface IUserNotificationInboxService
{
    Task<int> GetUnreadCountAsync(string userId, CancellationToken ct = default);

    Task<UserNotificationInboxPageData> GetInboxPageAsync(
        UserNotificationInboxQuery query,
        CancellationToken ct = default);

    Task<UserNotification?> GetOwnedAsync(string userId, int id, CancellationToken ct = default);

    Task<UserNotificationMutationResult> MarkReadAsync(
        string userId,
        int id,
        CancellationToken ct = default);

    Task<UserNotificationMutationResult> MarkReadManyAsync(
        string userId,
        IReadOnlyList<int> ids,
        CancellationToken ct = default);

    Task<UserNotificationMutationResult> MarkAllReadAsync(
        string userId,
        int? type = null,
        CancellationToken ct = default);

    Task<UserNotificationMutationResult> DeleteAsync(
        string userId,
        int id,
        CancellationToken ct = default);

    Task<UserNotificationMutationResult> DeleteManyAsync(
        string userId,
        IReadOnlyList<int> ids,
        CancellationToken ct = default);

    Task MarkReadIfUnreadAsync(UserNotification notification, CancellationToken ct = default);
}
