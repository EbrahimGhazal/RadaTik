using RadaTik.Models;

namespace RadaTik.Services.MikroTik;

public interface IMikroTikServerCatalogService
{
    Task<IReadOnlyList<MikroTikServer>> ListForNetworksAsync(
        IReadOnlyCollection<int> networkIds,
        bool showAllNetworks,
        int effectiveNetworkId,
        CancellationToken ct = default);

    Task<MikroTikServer?> GetInNetworkAsync(
        int serverId,
        int networkId,
        bool includeSectors = false,
        bool track = false,
        CancellationToken ct = default);

    Task<MikroTikServerDeletePreview?> GetDeletePreviewAsync(
        int serverId,
        int networkId,
        CancellationToken ct = default);

    Task<MikroTikServerUpdateResult> UpdateAsync(
        int serverId,
        int networkId,
        MikroTikServer patch,
        CancellationToken ct = default);

    Task<MikroTikServerDeactivateResult> DeactivateAsync(
        int serverId,
        int networkId,
        CancellationToken ct = default);
}
