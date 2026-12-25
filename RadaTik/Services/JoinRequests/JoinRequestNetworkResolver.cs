using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;

namespace RadaTik.Services.JoinRequests;

public static class JoinRequestNetworkResolver
{
    public static async Task<int?> ResolveFromProfileAsync(
        ApplicationDbContext db,
        int? profileId,
        CancellationToken cancellationToken = default)
    {
        if (!profileId.HasValue)
        {
            return await ResolvePublicSiteNetworkIdAsync(db, cancellationToken);
        }

        int? networkId = await db.Profiles
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(p => p.Id == profileId.Value)
            .Select(p => p.NetworkId)
            .FirstOrDefaultAsync(cancellationToken);

        return networkId ?? await ResolvePublicSiteNetworkIdAsync(db, cancellationToken);
    }

    public static async Task<int?> ResolvePublicSiteNetworkIdAsync(
        ApplicationDbContext db,
        CancellationToken cancellationToken = default)
    {
        List<Network> mains = await db.Networks
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(n => n.ParentNetworkId == null && n.Status != NetworkStatus.Inactive)
            .OrderBy(n => n.Id)
            .ToListAsync(cancellationToken);

        if (mains.Count == 1)
        {
            return mains[0].Id;
        }

        Network? branded = mains.FirstOrDefault(n =>
            ContainsBrand(n.Name));
        return branded?.Id;
    }

    private static bool ContainsBrand(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        return name.Contains("SkyBeam", StringComparison.OrdinalIgnoreCase)
            || name.Contains("RadaTik", StringComparison.OrdinalIgnoreCase)
            || name.Contains("سكاي", StringComparison.OrdinalIgnoreCase)
            || name.Contains("راداتك", StringComparison.OrdinalIgnoreCase);
    }
}
