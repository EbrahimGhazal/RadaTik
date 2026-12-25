using RadaTik.Dtos.Traffic;

namespace RadaTik.Services.Traffic;

public interface ITrafficInterfaceCatalogStore
{
    Task UpsertAsync(int networkId, int serverId, string serverName, IReadOnlyList<InterfaceTrafficLineDto> interfaces, CancellationToken ct = default);

    Task<TrafficInterfaceCatalogDto?> TryLoadAsync(int serverId, CancellationToken ct = default);
}
