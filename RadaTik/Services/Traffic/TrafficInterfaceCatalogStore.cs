using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Dtos.Traffic;
using RadaTik.Models;

namespace RadaTik.Services.Traffic;

public sealed class TrafficInterfaceCatalogStore : ITrafficInterfaceCatalogStore
{
    private readonly ApplicationDbContext _db;

    public TrafficInterfaceCatalogStore(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task UpsertAsync(
        int networkId,
        int serverId,
        string serverName,
        IReadOnlyList<InterfaceTrafficLineDto> interfaces,
        CancellationToken ct = default)
    {
        if (serverId <= 0 || interfaces == null || interfaces.Count == 0)
        {
            return;
        }

        var keep = interfaces
            .Where(i => !string.IsNullOrWhiteSpace(i.Name) && !MikroTikTrafficSnapshotReader.IsDynamicPppoe(i.Name, i.Type))
            .GroupBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .Take(200)
            .ToList();

        if (keep.Count == 0)
        {
            return;
        }

        var existing = await _db.MikroTikInterfaceCatalogEntries
            .Where(e => e.MikroTikServerId == serverId)
            .ToListAsync(ct);

        var byName = existing.ToDictionary(e => e.InterfaceName, StringComparer.OrdinalIgnoreCase);
        var utc = DateTime.UtcNow;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var iface in keep)
        {
            seen.Add(iface.Name);
            if (byName.TryGetValue(iface.Name, out var row))
            {
                row.Type = iface.Type ?? "";
                row.Running = iface.Running;
                row.IsBridge = iface.IsBridge;
                row.MemberOfBridge = iface.MemberOfBridge;
                row.UpdatedAtUtc = utc;
                row.NetworkId = networkId;
            }
            else
            {
                _db.MikroTikInterfaceCatalogEntries.Add(new MikroTikInterfaceCatalogEntry
                {
                    MikroTikServerId = serverId,
                    NetworkId = networkId,
                    InterfaceName = iface.Name.Length > 128 ? iface.Name[..128] : iface.Name,
                    Type = (iface.Type ?? "").Length > 64 ? iface.Type![..64] : (iface.Type ?? ""),
                    Running = iface.Running,
                    IsBridge = iface.IsBridge,
                    MemberOfBridge = iface.MemberOfBridge,
                    UpdatedAtUtc = utc,
                });
            }
        }

        foreach (var stale in existing.Where(e => !seen.Contains(e.InterfaceName)))
        {
            // Preserve rows that carry company-configured alert thresholds even if the
            // interface is temporarily missing from the live MikroTik catalog.
            if (stale.HasTrafficAlertCustomization)
            {
                stale.Running = false;
                stale.UpdatedAtUtc = utc;
                continue;
            }

            _db.MikroTikInterfaceCatalogEntries.Remove(stale);
        }

        await _db.SaveChangesAsync(ct);
        _ = serverName;
    }

    public async Task<TrafficInterfaceCatalogDto?> TryLoadAsync(int serverId, CancellationToken ct = default)
    {
        var rows = await _db.MikroTikInterfaceCatalogEntries.AsNoTracking()
            .Where(e => e.MikroTikServerId == serverId)
            .OrderBy(e => e.InterfaceName)
            .ToListAsync(ct);

        if (rows.Count == 0)
        {
            return null;
        }

        var serverName = await _db.MikroTikServers.AsNoTracking()
            .Where(s => s.Id == serverId)
            .Select(s => s.Name)
            .FirstOrDefaultAsync(ct);

        return new TrafficInterfaceCatalogDto
        {
            ServerId = serverId,
            ServerName = serverName ?? $"Server #{serverId}",
            UpdatedAtUtcIso = rows.Max(r => r.UpdatedAtUtc).ToString("o"),
            Interfaces = rows.Select(r => new TrafficInterfaceCatalogEntryDto
            {
                Name = r.InterfaceName,
                Type = r.Type,
                Running = r.Running,
                IsBridge = r.IsBridge,
                MemberOfBridge = r.MemberOfBridge,
            }).ToList(),
        };
    }
}
