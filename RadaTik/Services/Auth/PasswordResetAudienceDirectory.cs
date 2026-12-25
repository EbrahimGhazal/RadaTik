using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Security;

namespace RadaTik.Services.Auth;

public interface IPasswordResetAudienceDirectory
{
    /// <summary>
    /// معرّفات المستخدمين الذين تُراجع طلباتهم اليدوية من الجهة المحددة (للتوافق مع الطلبات القديمة).
    /// </summary>
    Task<HashSet<string>> GetRequesterUserIdsAsync(
        PasswordResetAudience audience,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// يصفّي طلبات الاستعادة حسب الجهة المحفوظة، مع توافق Notes/الأدوار للسجلات القديمة.
    /// </summary>
    IQueryable<PasswordResetRequest> FilterRequestsForAudience(
        IQueryable<PasswordResetRequest> query,
        PasswordResetAudience audience,
        IReadOnlyCollection<string> legacyRequesterUserIds);
}

/// <summary>
/// دليل مشترك لصناديق طلبات الاستعادة (مدير الشركة / مدير النظام).
/// </summary>
public sealed class PasswordResetAudienceDirectory(ApplicationDbContext db) : IPasswordResetAudienceDirectory
{
    public Task<HashSet<string>> GetRequesterUserIdsAsync(
        PasswordResetAudience audience,
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<string> roleNames = audience switch
        {
            PasswordResetAudience.SystemAdmin =>
            [
                RoleNames.CollectionPoint,
                RoleNames.NetworkAdministrator,
                RoleNames.SystemEmployee
            ],
            _ =>
            [
                RoleNames.CompanyEmployee,
                RoleNames.EmployeeLegacy,
                RoleNames.Client
            ]
        };

        return ResolveUserIdsByRolesAsync(roleNames, cancellationToken);
    }

    public IQueryable<PasswordResetRequest> FilterRequestsForAudience(
        IQueryable<PasswordResetRequest> query,
        PasswordResetAudience audience,
        IReadOnlyCollection<string> legacyRequesterUserIds)
    {
        int audienceValue = (int)audience;
        string legacyMarker = audience == PasswordResetAudience.SystemAdmin
            ? "Target:SystemAdmin"
            : "Target:CompanyAdmin";

        return query.Where(p =>
            p.ResetMethod == PasswordResetMethod.AdminRequest
            && (p.TargetAudience == audienceValue
                || (p.TargetAudience == 0
                    && ((p.Notes != null && p.Notes.Contains(legacyMarker))
                        || legacyRequesterUserIds.Contains(p.UserId)))));
    }

    private async Task<HashSet<string>> ResolveUserIdsByRolesAsync(
        IReadOnlyList<string> roleNames,
        CancellationToken cancellationToken)
    {
        List<string> roleIds = await db.Roles
            .AsNoTracking()
            .Where(r => roleNames.Contains(r.Name!))
            .Select(r => r.Id)
            .ToListAsync(cancellationToken);

        if (roleIds.Count == 0)
        {
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        List<string> userIds = await db.UserRoles
            .AsNoTracking()
            .Where(ur => roleIds.Contains(ur.RoleId))
            .Select(ur => ur.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);

        return new HashSet<string>(userIds, StringComparer.OrdinalIgnoreCase);
    }
}
