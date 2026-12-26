using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Domain.Common;
using RadaTik.Models;
using RadaTik.Services.Notifications;

namespace RadaTik.Services.ClientPortal;

public sealed class ClientPortalNotificationService(
    ApplicationDbContext context,
    IUserNotificationInboxService? inbox = null)
    : ApplicationServiceBase(context), IClientPortalNotificationService
{
    private const int ListTake = 200;
    private readonly IUserNotificationInboxService _inbox = inbox ?? new UserNotificationInboxService(context);

    public async Task<int> GetUnreadCountAsync(string userId, CancellationToken ct = default)
    {
        IReadOnlyCollection<string> staleKeys = await FindStalePriceOfferKeysAsync(userId, ct);
        IQueryable<UserNotification> unread = Db.UserNotifications
            .AsNoTracking()
            .Where(n => n.UserId == userId && !n.IsRead);
        if (staleKeys.Count > 0)
        {
            unread = unread.Where(n => !staleKeys.Contains(n.Key));
        }

        return await unread.CountAsync(ct);
    }

    public async Task<IReadOnlyList<UserNotification>> ListAsync(
        string userId,
        bool unreadOnly = false,
        CancellationToken ct = default)
    {
        IQueryable<UserNotification> query = Db.UserNotifications
            .AsNoTracking()
            .Where(n => n.UserId == userId);

        if (unreadOnly)
        {
            query = query.Where(n => !n.IsRead);
        }

        List<UserNotification> items = await query
            .OrderByDescending(n => n.CreatedAt)
            .Take(ListTake)
            .ToListAsync(ct);

        return await FilterStalePriceOfferNotificationsAsync(items, ct);
    }

    public async Task<UserNotificationInboxPageData> ListPageAsync(
        string userId,
        UserNotificationInboxQuery query,
        CancellationToken ct = default)
    {
        IReadOnlyCollection<string> staleKeys = await FindStalePriceOfferKeysAsync(userId, ct);
        return await _inbox.GetInboxPageAsync(new UserNotificationInboxQuery
        {
            UserId = userId,
            UnreadOnly = query.UnreadOnly,
            Sort = query.Sort,
            Query = query.Query,
            When = query.When,
            Type = query.Type,
            Page = query.Page,
            PageSize = query.PageSize,
            ExcludeKeys = staleKeys
        }, ct);
    }

    private async Task<IReadOnlyCollection<string>> FindStalePriceOfferKeysAsync(
        string userId,
        CancellationToken ct)
    {
        List<UserNotification> offerNotes = await Db.UserNotifications
            .AsNoTracking()
            .Where(n => n.UserId == userId && n.Type == NotificationType.PriceOfferAvailable)
            .ToListAsync(ct);
        IReadOnlyList<UserNotification> visible = await FilterStalePriceOfferNotificationsAsync(offerNotes, ct);
        HashSet<string> visibleKeys = visible.Select(n => n.Key).ToHashSet(StringComparer.Ordinal);
        return offerNotes
            .Select(n => n.Key)
            .Where(key => !visibleKeys.Contains(key))
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>يخفي إشعارات عروض لم تعد Active حتى لا تبقى ظاهرة بعد الإخفاء/الحذف.</summary>
    private async Task<IReadOnlyList<UserNotification>> FilterStalePriceOfferNotificationsAsync(
        IReadOnlyList<UserNotification> items,
        CancellationToken ct)
    {
        List<int> offerIds = [];
        foreach (UserNotification n in items)
        {
            if (n.Type != NotificationType.PriceOfferAvailable)
            {
                continue;
            }

            int? offerId = TryParseNotificationEntityId(n.Key);
            if (offerId.HasValue)
            {
                offerIds.Add(offerId.Value);
            }
        }

        if (offerIds.Count == 0)
        {
            return items;
        }

        HashSet<int> activeIds = (await Db.CompanyPriceOffers.AsNoTracking()
                .Where(o => offerIds.Contains(o.Id) && o.Status == CompanyPriceOfferStatus.Active)
                .Select(o => o.Id)
                .ToListAsync(ct))
            .ToHashSet();

        return items
            .Where(n =>
            {
                if (n.Type != NotificationType.PriceOfferAvailable)
                {
                    return true;
                }

                int? offerId = TryParseNotificationEntityId(n.Key);
                // PriceOfferCancel:* يُبقى كإعلام إلغاء؛ PriceOffer:* فقط إن كان العرض Active
                if (offerId == null)
                {
                    return true;
                }

                if ((n.Key ?? string.Empty).StartsWith("PriceOfferCancel:", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                return activeIds.Contains(offerId.Value);
            })
            .ToList();
    }

    public async Task<ServiceResult<ClientPortalNotificationOpenResult>> OpenAsync(
        string userId,
        int id,
        CancellationToken ct = default)
    {
        UserNotification? row = await Db.UserNotifications
            .FirstOrDefaultAsync(n => n.Id == id && n.UserId == userId, ct);
        if (row == null)
        {
            return ServiceResult.Fail<ClientPortalNotificationOpenResult>("لم يتم العثور على الإشعار المطلوب.");
        }

        if (!row.IsRead)
        {
            row.IsRead = true;
            row.ReadAt = DateTime.Now;
            await Db.SaveChangesAsync(ct);
        }

        ClientPortalNotificationTarget target = await ResolveTargetAsync(row, ct);
        return ServiceResult.Ok(new ClientPortalNotificationOpenResult
        {
            Notification = row,
            Target = target
        });
    }

    private async Task<ClientPortalNotificationTarget> ResolveTargetAsync(
        UserNotification notification,
        CancellationToken ct)
    {
        switch (notification.Type)
        {
            case NotificationType.SubscriptionExpiring:
                return Action("RenewSubscription");
            case NotificationType.MaintenanceRequestSubmitted:
                return Action("MaintenanceRequests");
            case NotificationType.SpeedChangeRequestSubmitted:
                return Action("SpeedChangeRequests");
            case NotificationType.MaintenanceInvoiceIssued:
            {
                int? invoiceId = TryParseNotificationEntityId(notification.Key);
                if (invoiceId.HasValue)
                {
                    bool exists = await Db.MaintenanceInvoices
                        .AsNoTracking()
                        .AnyAsync(i => i.Id == invoiceId.Value, ct);
                    if (exists)
                    {
                        return Action("MaintenanceInvoices", invoiceId.Value);
                    }
                }

                return Action("MaintenanceInvoices");
            }
            case NotificationType.PriceOfferAvailable:
                return Action("Offers");
            default:
                return Action("Notifications");
        }
    }

    private static ClientPortalNotificationTarget Action(string action, int? id = null) =>
        new() { Action = action, Id = id };

    private static int? TryParseNotificationEntityId(string? key)
    {
        string[] parts = (key ?? string.Empty).Split(':', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            return null;
        }

        return int.TryParse(parts[1], out int id) ? id : null;
    }
}
