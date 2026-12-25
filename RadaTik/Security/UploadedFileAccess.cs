using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;

namespace RadaTik.Security;

/// <summary>
/// يقرر إن كان المستخدم الحالي يملك قراءة ملف خاص تحت /uploads.
/// المجلدات العامة تُفحص قبل استدعاء هذه الخدمة.
/// </summary>
public interface IUploadedFileAccess
{
    Task<bool> CanReadAsync(string relativePath, ClaimsPrincipal user, CancellationToken cancellationToken = default);
}

public sealed class UploadedFileAccess(
    ApplicationDbContext db,
    ICurrentNetworkScope scope) : IUploadedFileAccess
{
    public async Task<bool> CanReadAsync(
        string relativePath,
        ClaimsPrincipal user,
        CancellationToken cancellationToken = default)
    {
        if (user.Identity?.IsAuthenticated != true || !scope.IsFilterActive)
        {
            return false;
        }

        string[] parts = relativePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            return false;
        }

        if (scope.BypassAllNetworks || user.IsInRole(RoleNames.SystemAdministrator))
        {
            return true;
        }

        string folder = parts[0];
        if (folder.Equals("client-ids", StringComparison.OrdinalIgnoreCase))
        {
            return await CanReadClientIdAsync(parts, user, cancellationToken);
        }

        if (folder.Equals("warehouse-items", StringComparison.OrdinalIgnoreCase) ||
            folder.Equals("price-offers", StringComparison.OrdinalIgnoreCase) ||
            folder.Equals("social-posts", StringComparison.OrdinalIgnoreCase))
        {
            return parts.Length >= 2 &&
                   int.TryParse(parts[1], out int networkId) &&
                   CanAccessNetwork(networkId);
        }

        if (folder.Equals("receipts", StringComparison.OrdinalIgnoreCase))
        {
            return await CanReadReceiptAsync(relativePath, user, cancellationToken);
        }

        if (folder.Equals("document-brand", StringComparison.OrdinalIgnoreCase))
        {
            return await CanReadDocumentBrandAsync(relativePath, cancellationToken);
        }

        return false;
    }

    private async Task<bool> CanReadClientIdAsync(
        string[] parts,
        ClaimsPrincipal user,
        CancellationToken cancellationToken)
    {
        if (parts.Length < 2 || !int.TryParse(parts[1], out int clientId))
        {
            return false;
        }

        Client? client = await db.Clients
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == clientId, cancellationToken);
        if (client?.NetworkId is not int networkId || !CanAccessNetwork(networkId))
        {
            return false;
        }

        if (!user.IsInRole(RoleNames.Client))
        {
            return true;
        }

        int? ownClientId = await ResolveClientIdAsync(user, cancellationToken);
        return ownClientId == clientId;
    }

    private async Task<bool> CanReadReceiptAsync(
        string relativePath,
        ClaimsPrincipal user,
        CancellationToken cancellationToken)
    {
        string publicPath = ToPublicPath(relativePath);
        int? ownerClientId = null;
        int? ownerNetworkId = null;

        var clientTopUp = await db.ClientWalletTopUpRequests
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(r => r.ReceiptImagePath == publicPath)
            .Select(r => new { r.ClientId, r.NetworkId })
            .FirstOrDefaultAsync(cancellationToken);
        if (clientTopUp != null)
        {
            ownerClientId = clientTopUp.ClientId;
            ownerNetworkId = clientTopUp.NetworkId;
        }

        if (ownerNetworkId == null)
        {
            ownerNetworkId = await db.NetworkTopUpRequests
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(r => r.ReceiptImagePath == publicPath)
                .Select(r => (int?)r.NetworkId)
                .FirstOrDefaultAsync(cancellationToken);
        }

        if (ownerNetworkId == null)
        {
            var intent = await db.ClientPaymentIntents
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(r => r.ReceiptImagePath == publicPath)
                .Select(r => new { r.ClientId, r.NetworkId })
                .FirstOrDefaultAsync(cancellationToken);
            if (intent != null)
            {
                ownerClientId = intent.ClientId;
                ownerNetworkId = intent.NetworkId;
            }
        }

        if (ownerNetworkId == null)
        {
            var collectionTopUp = await db.CollectionPointTopUpRequests
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(r => r.ReceiptImagePath == publicPath)
                .Select(r => new { r.TargetNetworkId, r.CollectionPointAccountId })
                .FirstOrDefaultAsync(cancellationToken);
            if (collectionTopUp != null)
            {
                ownerNetworkId = collectionTopUp.TargetNetworkId
                    ?? await db.CollectionPointAccounts
                        .IgnoreQueryFilters()
                        .AsNoTracking()
                        .Where(a => a.Id == collectionTopUp.CollectionPointAccountId)
                        .Select(a => a.NetworkId)
                        .FirstOrDefaultAsync(cancellationToken);
            }
        }

        if (ownerNetworkId is not int networkId || !CanAccessNetwork(networkId))
        {
            return false;
        }

        if (!user.IsInRole(RoleNames.Client) || ownerClientId == null)
        {
            return true;
        }

        int? ownClientId = await ResolveClientIdAsync(user, cancellationToken);
        return ownClientId == ownerClientId;
    }

    private async Task<bool> CanReadDocumentBrandAsync(string relativePath, CancellationToken cancellationToken)
    {
        string publicPath = ToPublicPath(relativePath);
        int? networkId = await db.CompanyDocumentAppearances
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(a => a.CustomLogoPath == publicPath ||
                        a.StampImagePath == publicPath ||
                        a.SignatureImagePath == publicPath)
            .Select(a => (int?)a.CompanyNetworkId)
            .FirstOrDefaultAsync(cancellationToken);

        return networkId is int id && CanAccessNetwork(id);
    }

    private bool CanAccessNetwork(int networkId) =>
        scope.AccessibleNetworkIds.Contains(networkId);

    private async Task<int?> ResolveClientIdAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        string? userId = user.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            return null;
        }

        return await db.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.ClientId)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private static string ToPublicPath(string relativePath) =>
        "/uploads/" + relativePath.Replace('\\', '/').Trim('/');
}
