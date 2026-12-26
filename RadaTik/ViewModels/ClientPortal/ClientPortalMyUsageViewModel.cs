using RadaTik.Services.Traffic;

namespace RadaTik.ViewModels.ClientPortal;

public sealed class ClientPortalMyUsageViewModel
{
    public string ClientName { get; init; } = "";
    public string ProfileName { get; init; } = "";
    public ClientMonthlyDownloadHistory History { get; init; } = new();
    public ClientPortalHomeUsageViewModel Daily { get; init; } = new();
    public string DailyChartJson { get; init; } = "{\"labels\":[],\"values\":[],\"formatted\":[],\"unit\":\"م.ب\",\"monthLabel\":\"\"}";
}
