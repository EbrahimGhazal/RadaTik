using RadaTik.Models;

namespace RadaTik.Services.ClientPortal;

public interface IClientPortalHomeQueryService
{
    Task<ClientPortalHomeDashboardData> GetDashboardAsync(Client client, CancellationToken ct = default);
}
