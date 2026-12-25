using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;

namespace RadaTik.Services.Clients;

/// <summary>
/// نقاط التحصيل المتاحة لمشترك عند طلب تغذية الرصيد:
/// - المرتبطة بنطاق شركته (الشبكة الأم + الفروع)
/// - المستقلة (NetworkId = null) التي تخدم كل الشركات
/// </summary>
public static class ClientPortalCollectionPointSelector
{
    public static async Task<List<int>> GetEligibleNetworkScopeIdsAsync(
        ApplicationDbContext db,
        int clientNetworkId,
        CancellationToken ct = default)
    {
        List<int> scope = await PricingChargeHelper.GetCompanyScopeNetworkIdsForSelectedAsync(
            db,
            clientNetworkId,
            ct);
        if (scope.Count == 0)
        {
            scope = [clientNetworkId];
        }

        return scope;
    }

    public static IQueryable<CollectionPointAccount> QueryEligibleAccounts(
        ApplicationDbContext db,
        IReadOnlyList<int> companyScopeNetworkIds)
    {
        // لا نقيّد بنقطة تحصيل مربوطة بنفس NetworkId فقط:
        // معظم نقاط التحصيل مستقلة (NetworkId=null) أو مربوطة بالشركة الأم بينما المشترك على فرع.
        return db.CollectionPointAccounts
            .AsNoTracking()
            .Include(a => a.User)
            .Where(a =>
                a.User != null
                && a.User.IsActive
                && (
                    a.NetworkId == null
                    || (a.NetworkId.HasValue && companyScopeNetworkIds.Contains(a.NetworkId.Value))
                    || (a.User.NetworkId.HasValue && companyScopeNetworkIds.Contains(a.User.NetworkId.Value))
                ));
    }

    public static async Task<bool> IsEligibleAccountAsync(
        ApplicationDbContext db,
        int collectionPointAccountId,
        int clientNetworkId,
        CancellationToken ct = default)
    {
        List<int> scope = await GetEligibleNetworkScopeIdsAsync(db, clientNetworkId, ct);
        return await QueryEligibleAccounts(db, scope)
            .AnyAsync(a => a.Id == collectionPointAccountId, ct);
    }

    public static async Task<bool> HasAnyEligibleAsync(
        ApplicationDbContext db,
        int clientNetworkId,
        CancellationToken ct = default)
    {
        List<int> scope = await GetEligibleNetworkScopeIdsAsync(db, clientNetworkId, ct);
        return await QueryEligibleAccounts(db, scope).AnyAsync(ct);
    }
}
