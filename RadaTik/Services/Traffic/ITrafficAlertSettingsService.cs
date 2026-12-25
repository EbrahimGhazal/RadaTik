using RadaTik.ViewModels.MikroTikServers;

namespace RadaTik.Services.Traffic;

public interface ITrafficAlertSettingsService
{
    Task<TrafficAlertSettingsViewModel?> GetAsync(int serverId, int networkId, CancellationToken cancellationToken = default);

    Task<TrafficAlertSettingsSaveResult> SaveAsync(
        TrafficAlertSettingsViewModel model,
        int networkId,
        CancellationToken cancellationToken = default);
}

public sealed record TrafficAlertSettingsSaveResult(bool Succeeded, string? ErrorMessage = null)
{
    public static TrafficAlertSettingsSaveResult Ok() => new(true);

    public static TrafficAlertSettingsSaveResult Fail(string message) => new(false, message);
}
