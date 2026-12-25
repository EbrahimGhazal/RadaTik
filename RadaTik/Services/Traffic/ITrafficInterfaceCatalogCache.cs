using RadaTik.Dtos.Traffic;

namespace RadaTik.Services.Traffic;

public interface ITrafficInterfaceCatalogCache
{
    void Upsert(
        int serverId,
        string serverName,
        IReadOnlyList<InterfaceTrafficLineDto> interfaces,
        bool dynamicPppoeLoaded = false);

    bool TryGet(int serverId, out TrafficInterfaceCatalogDto? catalog);

    IReadOnlyList<TrafficInterfaceCatalogDto> GetMany(IEnumerable<int> serverIds);
}
