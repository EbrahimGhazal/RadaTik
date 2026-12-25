using System.Collections.Concurrent;
using RadaTik.Dtos.Traffic;

namespace RadaTik.Services.Traffic;

public sealed class TrafficInterfaceCatalogCache : ITrafficInterfaceCatalogCache
{
    private readonly ConcurrentDictionary<int, TrafficInterfaceCatalogDto> _byServerId = new();

    public void Upsert(
        int serverId,
        string serverName,
        IReadOnlyList<InterfaceTrafficLineDto> interfaces,
        bool dynamicPppoeLoaded = false)
    {
        if (serverId <= 0 || interfaces == null || interfaces.Count == 0)
        {
            return;
        }

        var map = new Dictionary<string, TrafficInterfaceCatalogEntryDto>(StringComparer.OrdinalIgnoreCase);
        var loaded = dynamicPppoeLoaded;
        // A live poll often carries one monitored port. Merge it into the catalog so it
        // does not erase the other ports, bridges, and subscriber sessions.
        if (!dynamicPppoeLoaded &&
            _byServerId.TryGetValue(serverId, out var existing) &&
            existing != null)
        {
            loaded = existing.DynamicPppoeLoaded;
            foreach (var old in existing.Interfaces)
            {
                if (!string.IsNullOrWhiteSpace(old.Name))
                {
                    map[old.Name] = old;
                }
            }
        }

        foreach (var iface in interfaces)
        {
            if (string.IsNullOrWhiteSpace(iface.Name))
            {
                continue;
            }

            map[iface.Name] = new TrafficInterfaceCatalogEntryDto
            {
                Name = iface.Name,
                Type = iface.Type ?? "",
                Running = iface.Running,
                IsBridge = iface.IsBridge,
                MemberOfBridge = iface.MemberOfBridge,
            };
        }

        if (map.Count == 0)
        {
            return;
        }

        _byServerId[serverId] = new TrafficInterfaceCatalogDto
        {
            ServerId = serverId,
            ServerName = serverName ?? $"Server #{serverId}",
            UpdatedAtUtcIso = DateTime.UtcNow.ToString("o"),
            DynamicPppoeLoaded = loaded,
            Interfaces = map.Values
                .OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
                .ToList(),
        };
    }

    public bool TryGet(int serverId, out TrafficInterfaceCatalogDto? catalog)
    {
        if (_byServerId.TryGetValue(serverId, out var found))
        {
            catalog = found;
            return true;
        }

        catalog = null;
        return false;
    }

    public IReadOnlyList<TrafficInterfaceCatalogDto> GetMany(IEnumerable<int> serverIds)
    {
        var result = new List<TrafficInterfaceCatalogDto>();
        foreach (var id in serverIds.Distinct())
        {
            if (_byServerId.TryGetValue(id, out var catalog))
            {
                result.Add(catalog);
            }
        }

        return result;
    }
}
