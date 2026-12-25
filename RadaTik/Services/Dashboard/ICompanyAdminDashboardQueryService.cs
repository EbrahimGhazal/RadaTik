namespace RadaTik.Services.Dashboard;

public interface ICompanyAdminDashboardQueryService
{
    Task<CompanyAdminDashboardSnapshot> GetIndexSnapshotAsync(int networkId, CancellationToken ct = default);

    Task<CompanyAdminOperationsSnapshot> GetOperationsSnapshotAsync(int networkId, CancellationToken ct = default);
}
