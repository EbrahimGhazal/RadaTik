using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Domain.Common;
using RadaTik.Models;

namespace RadaTik.Services.ClientPortal;

public sealed class ClientPortalHomeQueryService(ApplicationDbContext context)
    : ApplicationServiceBase(context), IClientPortalHomeQueryService
{
    public async Task<ClientPortalHomeDashboardData> GetDashboardAsync(
        Client client,
        CancellationToken ct = default)
    {
        int pendingMaintenance = await Db.MaintenanceRequests
            .CountAsync(m => m.ClientId == client.Id && m.Status == MaintenanceRequestStatus.Pending, ct);

        int pendingSpeedChange = await Db.SpeedChangeRequests
            .CountAsync(s => s.ClientId == client.Id && s.Status == SpeedChangeRequestStatus.Pending, ct);

        bool hasLiveTraffic = false;
        int? trafficNetworkId = null;
        int? trafficServerId = null;
        string trafficPppUser = "";

        if (client.MikroTikServerId.HasValue && client.MikroTikServer != null)
        {
            MikroTikServer srv = client.MikroTikServer;
            if (srv.IsActive && srv.NetworkId.HasValue)
            {
                hasLiveTraffic = true;
                trafficNetworkId = srv.NetworkId.Value;
                trafficServerId = srv.Id;
                trafficPppUser = client.UserName ?? "";
            }
        }

        return new ClientPortalHomeDashboardData
        {
            PendingMaintenanceRequests = pendingMaintenance,
            PendingSpeedChangeRequests = pendingSpeedChange,
            HasLiveTraffic = hasLiveTraffic,
            TrafficNetworkId = trafficNetworkId,
            TrafficServerId = trafficServerId,
            TrafficPppUser = trafficPppUser
        };
    }
}
