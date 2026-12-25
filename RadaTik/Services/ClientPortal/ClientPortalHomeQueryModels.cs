namespace RadaTik.Services.ClientPortal;

public sealed class ClientPortalHomeDashboardData
{
    public int PendingMaintenanceRequests { get; init; }
    public int PendingSpeedChangeRequests { get; init; }
    public bool HasLiveTraffic { get; init; }
    public int? TrafficNetworkId { get; init; }
    public int? TrafficServerId { get; init; }
    public string TrafficPppUser { get; init; } = "";
}
