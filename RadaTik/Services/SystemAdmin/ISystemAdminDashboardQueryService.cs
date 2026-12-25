namespace RadaTik.Services.SystemAdmin;

public interface ISystemAdminDashboardQueryService
{
    Task<SystemAdminDashboardStats> GetDashboardStatsAsync(CancellationToken ct = default);
}
