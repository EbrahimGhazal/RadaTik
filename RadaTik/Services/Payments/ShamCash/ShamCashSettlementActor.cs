using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Security;

namespace RadaTik.Services.Payments.ShamCash;

public static class ShamCashSettlementActor
{
    public static async Task<string?> ResolveUserIdAsync(
        ApplicationDbContext db,
        ShamCashEpayOptions options,
        string? preferredUserId,
        CancellationToken ct = default)
    {
        foreach (string? candidate in new[] { preferredUserId, options.SettlementActorUserId })
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                continue;
            }

            string id = candidate.Trim();
            if (await db.Users.AsNoTracking().AnyAsync(u => u.Id == id, ct))
            {
                return id;
            }
        }

        return await (
            from ur in db.UserRoles.AsNoTracking()
            join r in db.Roles.AsNoTracking() on ur.RoleId equals r.Id
            where r.Name == RoleNames.SystemAdministrator
            select ur.UserId).FirstOrDefaultAsync(ct);
    }
}
