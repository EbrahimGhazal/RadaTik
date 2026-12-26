using RadaTik.Domain.Common;
using RadaTik.Models;
using RadaTik.Services.Notifications;

namespace RadaTik.Services.ClientPortal;

public interface IClientPortalNotificationService
{
    Task<int> GetUnreadCountAsync(string userId, CancellationToken ct = default);

    Task<IReadOnlyList<UserNotification>> ListAsync(
        string userId,
        bool unreadOnly = false,
        CancellationToken ct = default);

    Task<UserNotificationInboxPageData> ListPageAsync(
        string userId,
        UserNotificationInboxQuery query,
        CancellationToken ct = default);

    /// <summary>تعليم وضع كمقروء (إن لزم) وإرجاع هدف التنقّل، أو فشل إن لم يُوجد الإشعار.</summary>
    Task<ServiceResult<ClientPortalNotificationOpenResult>> OpenAsync(
        string userId,
        int id,
        CancellationToken ct = default);
}
