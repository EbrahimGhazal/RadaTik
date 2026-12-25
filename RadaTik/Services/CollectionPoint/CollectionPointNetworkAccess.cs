using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;

namespace RadaTik.Services.CollectionPoint;

/// <summary>
/// نقطة التحصيل المرتبطة بشركة تُحصر بتلك الشركة وشبكاتها الفرعية.
/// الحساب بلا NetworkId يبقى نقطة عامة عبر الشركات كما في اعتماد مدير النظام.
/// </summary>
public static class CollectionPointNetworkAccess
{
    public static async Task<CollectionPointAccessScope> ResolveAsync(
        ApplicationDbContext db,
        ApplicationUser user,
        CancellationToken cancellationToken = default)
    {
        CollectionPointAccount? account = await db.CollectionPointAccounts
            .AsNoTracking()
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(a => a.UserId == user.Id, cancellationToken);

        int? networkId = account?.NetworkId ?? user.NetworkId;
        if (!networkId.HasValue)
        {
            return CollectionPointAccessScope.PlatformWide;
        }

        int mainId = networkId.Value;
        List<int> ids = await db.Networks
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(n => n.Id == mainId || n.ParentNetworkId == mainId)
            .Select(n => n.Id)
            .ToListAsync(cancellationToken);

        if (ids.Count == 0)
        {
            ids.Add(mainId);
        }

        return new CollectionPointAccessScope(false, ids);
    }
}

public sealed record CollectionPointAccessScope(bool IsPlatformWide, IReadOnlyList<int> NetworkIds)
{
    public static CollectionPointAccessScope PlatformWide { get; } = new(true, Array.Empty<int>());

    public bool CanAccess(int networkId) =>
        IsPlatformWide || NetworkIds.Contains(networkId);
}
