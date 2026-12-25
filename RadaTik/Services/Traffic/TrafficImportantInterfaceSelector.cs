using RadaTik.Dtos.Traffic;

namespace RadaTik.Services.Traffic;

/// <summary>
/// Chooses which interfaces are worth persisting for history (uplink + alert targets + busiest ports).
/// Avoids writing every VLAN/bridge member on every sample cycle.
/// </summary>
public static class TrafficImportantInterfaceSelector
{
    public const int DefaultMaxPerServer = 8;

    public static IReadOnlyList<InterfaceTrafficLineDto> Select(
        IReadOnlyList<InterfaceTrafficLineDto> interfaces,
        IReadOnlySet<string>? alertEnabledNames = null,
        int maxPerServer = DefaultMaxPerServer)
    {
        if (interfaces == null || interfaces.Count == 0)
        {
            return Array.Empty<InterfaceTrafficLineDto>();
        }

        maxPerServer = Math.Clamp(maxPerServer, 1, 32);
        var byName = new Dictionary<string, InterfaceTrafficLineDto>(StringComparer.OrdinalIgnoreCase);
        foreach (InterfaceTrafficLineDto iface in interfaces)
        {
            if (string.IsNullOrWhiteSpace(iface.Name)
                || MikroTikTrafficSnapshotReader.IsDynamicPppoe(iface.Name, iface.Type))
            {
                continue;
            }

            byName[iface.Name] = iface;
        }

        if (byName.Count == 0)
        {
            return Array.Empty<InterfaceTrafficLineDto>();
        }

        var catalogEntries = byName.Values
            .Select(i => new TrafficInterfaceCatalogEntryDto
            {
                Name = i.Name,
                Type = i.Type,
                Running = i.Running,
                IsBridge = i.IsBridge,
                MemberOfBridge = i.MemberOfBridge,
            })
            .ToList();

        var selected = new Dictionary<string, InterfaceTrafficLineDto>(StringComparer.OrdinalIgnoreCase);

        string? uplink = MikroTikTrafficSnapshotReader.SuggestUplinkName(catalogEntries);
        if (!string.IsNullOrWhiteSpace(uplink) && byName.TryGetValue(uplink, out InterfaceTrafficLineDto? uplinkRow))
        {
            selected[uplinkRow.Name] = uplinkRow;
        }

        if (alertEnabledNames != null)
        {
            foreach (string name in alertEnabledNames)
            {
                if (byName.TryGetValue(name, out InterfaceTrafficLineDto? row))
                {
                    selected[row.Name] = row;
                }
            }
        }

        foreach (InterfaceTrafficLineDto row in byName.Values
                     .OrderByDescending(i => Math.Max(0d, i.RxBps) + Math.Max(0d, i.TxBps))
                     .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase))
        {
            if (selected.Count >= maxPerServer)
            {
                break;
            }

            selected[row.Name] = row;
        }

        return selected.Values
            .OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Server-level RX/TX for history: prefer uplink rates to avoid ether+bridge double counting.
    /// Falls back to the sum of the important set.
    /// </summary>
    public static (double RxBps, double TxBps, int InterfaceCount) ResolveServerTotals(
        IReadOnlyList<InterfaceTrafficLineDto> allInterfaces,
        IReadOnlyList<InterfaceTrafficLineDto> important)
    {
        string? uplink = MikroTikTrafficSnapshotReader.SuggestUplinkName(
            allInterfaces
                .Where(i => !MikroTikTrafficSnapshotReader.IsDynamicPppoe(i.Name, i.Type))
                .Select(i => new TrafficInterfaceCatalogEntryDto
                {
                    Name = i.Name,
                    Type = i.Type,
                    Running = i.Running,
                    IsBridge = i.IsBridge,
                })
                .ToList());

        if (!string.IsNullOrWhiteSpace(uplink))
        {
            InterfaceTrafficLineDto? uplinkRow = allInterfaces.FirstOrDefault(i =>
                string.Equals(i.Name, uplink, StringComparison.OrdinalIgnoreCase));
            if (uplinkRow != null)
            {
                return (
                    Math.Max(0d, uplinkRow.RxBps),
                    Math.Max(0d, uplinkRow.TxBps),
                    Math.Max(1, important.Count));
            }
        }

        double rx = important.Sum(i => Math.Max(0d, i.RxBps));
        double tx = important.Sum(i => Math.Max(0d, i.TxBps));
        return (rx, tx, important.Count);
    }
}
