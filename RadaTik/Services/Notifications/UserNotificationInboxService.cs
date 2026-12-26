using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;

namespace RadaTik.Services.Notifications;

public sealed class UserNotificationInboxService(ApplicationDbContext context) : IUserNotificationInboxService
{
    public Task<int> GetUnreadCountAsync(string userId, CancellationToken ct = default) =>
        context.UserNotifications
            .AsNoTracking()
            .CountAsync(n => n.UserId == userId && !n.IsRead, ct);

    public async Task<UserNotificationInboxPageData> GetInboxPageAsync(
        UserNotificationInboxQuery query,
        CancellationToken ct = default)
    {
        string normalizedSort = NotificationInbox.NormalizeSort(query.Sort);
        string? normalizedQuery = NotificationInbox.NormalizeQuery(query.Query);
        string normalizedWhen = NotificationInbox.NormalizeWhen(query.When);
        DateTime? whenStartUtc = NotificationInbox.ResolveWhenStartUtc(normalizedWhen, DateTime.UtcNow);
        bool hasType = NotificationInbox.TryGetTypeFilter(
            query.Type,
            out NotificationType? singleType,
            out bool isSmartPayGroup);

        IQueryable<UserNotification> typeSource = context.UserNotifications
            .AsNoTracking()
            .Where(n => n.UserId == query.UserId);
        if (query.ExcludeKeys is { Count: > 0 } excludedTypeKeys)
        {
            typeSource = typeSource.Where(n => !excludedTypeKeys.Contains(n.Key));
        }

        List<NotificationTypeChoice> typeChoices = await typeSource
            .GroupBy(n => n.Type)
            .Select(g => new NotificationTypeChoice
            {
                Value = (int)g.Key,
                Count = g.Count(),
                Unread = g.Count(x => !x.IsRead)
            })
            .ToListAsync(ct);

        foreach (NotificationTypeChoice choice in typeChoices)
        {
            choice.Label = NotificationInbox.TypeLabel((NotificationType)choice.Value);
        }

        typeChoices = NotificationInbox.CollapseTypeChoices(typeChoices);

        IQueryable<UserNotification> filtered = context.UserNotifications
            .AsNoTracking()
            .Where(n => n.UserId == query.UserId);

        if (query.UnreadOnly)
        {
            filtered = filtered.Where(n => !n.IsRead);
        }

        if (hasType)
        {
            if (isSmartPayGroup)
            {
                filtered = filtered.Where(n =>
                    n.Type == NotificationType.SmartPayProofSubmitted ||
                    n.Type == NotificationType.SmartPaySettled ||
                    n.Type == NotificationType.SmartPayRejected);
            }
            else if (singleType.HasValue)
            {
                NotificationType typeFilter = singleType.Value;
                filtered = filtered.Where(n => n.Type == typeFilter);
            }
        }

        if (whenStartUtc is DateTime startUtc)
        {
            filtered = filtered.Where(n => n.CreatedAt >= startUtc);
        }

        if (query.ExcludeKeys is { Count: > 0 } excludeKeys)
        {
            filtered = filtered.Where(n => !excludeKeys.Contains(n.Key));
        }

        if (normalizedQuery != null)
        {
            if (int.TryParse(normalizedQuery, out int numericId))
            {
                filtered = filtered.Where(n =>
                    n.Id == numericId ||
                    n.Title.Contains(normalizedQuery) ||
                    n.Message.Contains(normalizedQuery) ||
                    n.Key.Contains(normalizedQuery));
            }
            else
            {
                filtered = filtered.Where(n =>
                    n.Title.Contains(normalizedQuery) ||
                    n.Message.Contains(normalizedQuery) ||
                    n.Key.Contains(normalizedQuery));
            }
        }

        int filteredCount = await filtered.CountAsync(ct);
        int pageSize = NotificationInbox.NormalizePageSize(query.PageSize);
        int take = NotificationInbox.ResolveTake(pageSize);
        int totalPages = NotificationInbox.TotalPages(filteredCount, pageSize);
        int page = NotificationInbox.NormalizePage(query.Page, totalPages);
        IQueryable<UserNotification> sorted = NotificationInbox.ApplySort(filtered, normalizedSort);
        if (!NotificationInbox.ShowsAll(pageSize) && page > 1)
        {
            sorted = sorted.Skip((page - 1) * pageSize);
        }

        List<UserNotification> rows = await sorted
            .Take(take)
            .ToListAsync(ct);

        int? activeTypeValue = null;
        string? activeTypeLabel = null;
        if (hasType)
        {
            if (isSmartPayGroup)
            {
                activeTypeValue = NotificationInbox.SmartPayGroupFilter;
                activeTypeLabel = NotificationInbox.SmartPayGroupLabel;
            }
            else if (singleType.HasValue)
            {
                activeTypeValue = (int)singleType.Value;
                activeTypeLabel = NotificationInbox.TypeLabel(singleType.Value);
            }
        }

        return new UserNotificationInboxPageData
        {
            TypeChoices = typeChoices,
            Rows = rows,
            FilteredCount = filteredCount,
            Page = page,
            PageSize = pageSize,
            TotalPages = totalPages,
            NormalizedSort = normalizedSort,
            NormalizedQuery = normalizedQuery,
            NormalizedWhen = normalizedWhen,
            HasTypeFilter = hasType,
            TypeFilter = singleType,
            ActiveTypeValue = activeTypeValue,
            ActiveTypeLabel = activeTypeLabel
        };
    }

    public Task<UserNotification?> GetOwnedAsync(string userId, int id, CancellationToken ct = default) =>
        context.UserNotifications.FirstOrDefaultAsync(n => n.Id == id && n.UserId == userId, ct);

    public async Task<UserNotificationMutationResult> MarkReadAsync(
        string userId,
        int id,
        CancellationToken ct = default)
    {
        UserNotification? row = await context.UserNotifications
            .FirstOrDefaultAsync(n => n.Id == id && n.UserId == userId, ct);
        if (row == null)
        {
            return new UserNotificationMutationResult { NotFound = true };
        }

        if (!row.IsRead)
        {
            row.IsRead = true;
            row.ReadAt = DateTime.Now;
            await context.SaveChangesAsync(ct);
            return new UserNotificationMutationResult { AffectedCount = 1 };
        }

        return new UserNotificationMutationResult { AffectedCount = 0 };
    }

    public async Task<UserNotificationMutationResult> MarkReadManyAsync(
        string userId,
        IReadOnlyList<int> ids,
        CancellationToken ct = default)
    {
        int[] selected = ids
            .Where(id => id > 0)
            .Distinct()
            .Take(NotificationInbox.MaxBulkSelection)
            .ToArray();
        if (selected.Length == 0)
        {
            return new UserNotificationMutationResult { AffectedCount = 0 };
        }

        List<UserNotification> rows = await context.UserNotifications
            .Where(n => selected.Contains(n.Id) && n.UserId == userId && !n.IsRead)
            .ToListAsync(ct);

        DateTime readAt = DateTime.Now;
        foreach (UserNotification row in rows)
        {
            row.IsRead = true;
            row.ReadAt = readAt;
        }

        if (rows.Count > 0)
        {
            await context.SaveChangesAsync(ct);
        }

        return new UserNotificationMutationResult { AffectedCount = rows.Count };
    }

    public async Task<UserNotificationMutationResult> MarkAllReadAsync(
        string userId,
        int? type = null,
        CancellationToken ct = default)
    {
        IQueryable<UserNotification> query = context.UserNotifications
            .Where(n => n.UserId == userId && !n.IsRead);

        string? typeLabel = null;
        if (NotificationInbox.TryGetTypeFilter(type, out NotificationType? singleType, out bool isSmartPayGroup))
        {
            if (isSmartPayGroup)
            {
                query = query.Where(n =>
                    n.Type == NotificationType.SmartPayProofSubmitted ||
                    n.Type == NotificationType.SmartPaySettled ||
                    n.Type == NotificationType.SmartPayRejected);
                typeLabel = NotificationInbox.SmartPayGroupLabel;
            }
            else if (singleType.HasValue)
            {
                NotificationType typeFilter = singleType.Value;
                query = query.Where(n => n.Type == typeFilter);
                typeLabel = NotificationInbox.TypeLabel(typeFilter);
            }
        }

        int updated = await query.ExecuteUpdateAsync(setters => setters
            .SetProperty(n => n.IsRead, true)
            .SetProperty(n => n.ReadAt, DateTime.Now), ct);

        return new UserNotificationMutationResult
        {
            AffectedCount = updated,
            TypeLabel = typeLabel
        };
    }

    public async Task<UserNotificationMutationResult> DeleteAsync(
        string userId,
        int id,
        CancellationToken ct = default)
    {
        UserNotification? row = await context.UserNotifications
            .FirstOrDefaultAsync(n => n.Id == id && n.UserId == userId, ct);
        if (row == null)
        {
            return new UserNotificationMutationResult { NotFound = true };
        }

        context.UserNotifications.Remove(row);
        await context.SaveChangesAsync(ct);
        return new UserNotificationMutationResult { AffectedCount = 1 };
    }

    public async Task<UserNotificationMutationResult> DeleteManyAsync(
        string userId,
        IReadOnlyList<int> ids,
        CancellationToken ct = default)
    {
        int[] selected = ids
            .Where(id => id > 0)
            .Distinct()
            .Take(NotificationInbox.MaxBulkSelection)
            .ToArray();
        if (selected.Length == 0)
        {
            return new UserNotificationMutationResult { AffectedCount = 0 };
        }

        List<UserNotification> rows = await context.UserNotifications
            .Where(n => selected.Contains(n.Id) && n.UserId == userId)
            .ToListAsync(ct);
        if (rows.Count == 0)
        {
            return new UserNotificationMutationResult { AffectedCount = 0 };
        }

        context.UserNotifications.RemoveRange(rows);
        await context.SaveChangesAsync(ct);
        return new UserNotificationMutationResult { AffectedCount = rows.Count };
    }

    public async Task MarkReadIfUnreadAsync(UserNotification notification, CancellationToken ct = default)
    {
        if (notification.IsRead)
        {
            return;
        }

        notification.IsRead = true;
        notification.ReadAt = DateTime.Now;
        await context.SaveChangesAsync(ct);
    }
}
