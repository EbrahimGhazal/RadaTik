using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;

namespace RadaTik.Services.MikroTik;

public sealed class MikroTikServerCatalogService(ApplicationDbContext db) : IMikroTikServerCatalogService
{
    public async Task<IReadOnlyList<MikroTikServer>> ListForNetworksAsync(
        IReadOnlyCollection<int> networkIds,
        bool showAllNetworks,
        int effectiveNetworkId,
        CancellationToken ct = default)
    {
        IQueryable<MikroTikServer> serversQuery = db.MikroTikServers
            .Include(s => s.Network)
            .AsQueryable();

        if (showAllNetworks)
        {
            serversQuery = serversQuery.Where(s =>
                s.NetworkId.HasValue && networkIds.Contains(s.NetworkId.Value));
        }
        else
        {
            serversQuery = serversQuery.Where(s => s.NetworkId == effectiveNetworkId);
        }

        return await serversQuery.ToListAsync(ct);
    }

    public async Task<MikroTikServer?> GetInNetworkAsync(
        int serverId,
        int networkId,
        bool includeSectors = false,
        bool track = false,
        CancellationToken ct = default)
    {
        IQueryable<MikroTikServer> query = track
            ? db.MikroTikServers
            : db.MikroTikServers.AsNoTracking();

        if (includeSectors)
        {
            query = query.Include(m => m.Sectors);
        }

        return await query.FirstOrDefaultAsync(m => m.Id == serverId && m.NetworkId == networkId, ct);
    }

    public async Task<MikroTikServerDeletePreview?> GetDeletePreviewAsync(
        int serverId,
        int networkId,
        CancellationToken ct = default)
    {
        MikroTikServer? server = await db.MikroTikServers
            .Include(m => m.Sectors)
            .FirstOrDefaultAsync(m => m.Id == serverId && m.NetworkId == networkId, ct);
        if (server == null)
        {
            return null;
        }

        int linkedClients = await db.Clients.CountAsync(
            c => c.MikroTikServerId == serverId || c.ActiveServingServerId == serverId, ct);
        int linkedProfiles = await db.Profiles.CountAsync(p => p.MikroTikServerId == serverId, ct);
        List<MikroTikServer> replacements = await db.MikroTikServers
            .AsNoTracking()
            .Where(s => s.NetworkId == networkId && s.Id != serverId && s.IsActive)
            .OrderBy(s => s.Name)
            .ToListAsync(ct);

        return new MikroTikServerDeletePreview
        {
            Server = server,
            LinkedClientCount = linkedClients,
            LinkedProfileCount = linkedProfiles,
            ReplacementServers = replacements
        };
    }

    public async Task<MikroTikServerUpdateResult> UpdateAsync(
        int serverId,
        int networkId,
        MikroTikServer patch,
        CancellationToken ct = default)
    {
        MikroTikServer? existing = await db.MikroTikServers
            .FirstOrDefaultAsync(m => m.Id == serverId && m.NetworkId == networkId, ct);
        if (existing == null)
        {
            return MikroTikServerUpdateResult.Missing();
        }

        if (string.IsNullOrWhiteSpace(patch.Pass))
        {
            patch.Pass = existing.Pass;
        }

        string hostKey = (patch.Host ?? string.Empty).Trim();
        bool duplicateEndpoint = await db.MikroTikServers
            .AsNoTracking()
            .AnyAsync(s =>
                s.Id != serverId
                && s.NetworkId == networkId
                && s.Port == patch.Port
                && s.Host.ToLower() == hostKey.ToLower(), ct);
        if (duplicateEndpoint)
        {
            return MikroTikServerUpdateResult.Duplicate();
        }

        try
        {
            existing.Name = patch.Name;
            existing.Host = hostKey;
            existing.Port = patch.Port;
            existing.User = patch.User;
            existing.Pass = patch.Pass;
            existing.Notes = patch.Notes;
            existing.UserID = patch.UserID;
            existing.IsActive = patch.IsActive;
            existing.CreatedAt = patch.CreatedAt;
            existing.NetworkId = networkId;
            existing.UpdatedAt = DateTime.Now;
            await db.SaveChangesAsync(ct);
            return MikroTikServerUpdateResult.Ok();
        }
        catch (DbUpdateConcurrencyException)
        {
            bool stillExists = await db.MikroTikServers.AnyAsync(s => s.Id == serverId, ct);
            return stillExists
                ? MikroTikServerUpdateResult.Fail(
                    "تم تعديل السجل من جهة أخرى. أعد تحميل الصفحة وحاول مرة أخرى.",
                    concurrency: true)
                : MikroTikServerUpdateResult.Missing();
        }
        catch (DbUpdateException)
        {
            return MikroTikServerUpdateResult.Fail(
                "حدث خطأ أثناء تحديث البيانات. تحقق من عدم تكرار المضيف والمنفذ في نفس الشبكة.");
        }
    }

    public async Task<MikroTikServerDeactivateResult> DeactivateAsync(
        int serverId,
        int networkId,
        CancellationToken ct = default)
    {
        MikroTikServer? server = await db.MikroTikServers
            .FirstOrDefaultAsync(s => s.Id == serverId && s.NetworkId == networkId, ct);
        if (server == null)
        {
            return MikroTikServerDeactivateResult.Missing();
        }

        server.IsActive = false;
        server.UpdatedAt = DateTime.Now;
        await db.SaveChangesAsync(ct);
        return MikroTikServerDeactivateResult.Ok();
    }
}
