using RadaTik.Models;

namespace RadaTik.Services;

public static class MaintenanceQueueRules
{
    public const string Unassigned = "unassigned";
    public const string Overdue = "overdue";

    public static bool IsOpen(MaintenanceRequestStatus status) =>
        status != MaintenanceRequestStatus.Completed
        && status != MaintenanceRequestStatus.Rejected
        && status != MaintenanceRequestStatus.Cancelled;

    public static string Normalize(string? queue) =>
        (queue ?? string.Empty).Trim().ToLowerInvariant();

    public static IQueryable<MaintenanceRequest> Apply(
        IQueryable<MaintenanceRequest> query,
        string? queue,
        DateTime today)
    {
        string normalized = Normalize(queue);
        if (normalized == Unassigned)
        {
            return WhereUnassigned(query);
        }

        if (normalized == Overdue)
        {
            return WhereOverdue(query, today);
        }

        return query;
    }

    public static IQueryable<MaintenanceRequest> WhereUnassigned(IQueryable<MaintenanceRequest> query) =>
        query.Where(m =>
            m.Client != null
            && m.AssignedToId == null
            && m.Status != MaintenanceRequestStatus.Completed
            && m.Status != MaintenanceRequestStatus.Rejected
            && m.Status != MaintenanceRequestStatus.Cancelled);

    public static IQueryable<MaintenanceRequest> WhereOverdue(IQueryable<MaintenanceRequest> query, DateTime today) =>
        query.Where(m =>
            m.Client != null
            && m.ScheduledVisitDate.HasValue
            && m.ScheduledVisitDate.Value.Date < today
            && m.Status != MaintenanceRequestStatus.Completed
            && m.Status != MaintenanceRequestStatus.Rejected
            && m.Status != MaintenanceRequestStatus.Cancelled);

    public static IQueryable<MaintenanceRequest> ForNetwork(
        IQueryable<MaintenanceRequest> query,
        int networkId) =>
        query.Where(m => m.Client != null && m.Client.NetworkId == networkId);
}
