using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using RadaTik.Data;
using RadaTik.Models;

namespace RadaTik.Services.MikroTik;

public sealed class MikroTikServerDeleteService : IMikroTikServerDeleteService
{
    private readonly ApplicationDbContext _db;

    public MikroTikServerDeleteService(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<MikroTikServerDeleteResult> RemapProfilesToServerAsync(
        int sourceServerId,
        int targetServerId,
        int networkId,
        CancellationToken cancellationToken = default)
    {
        if (sourceServerId == targetServerId)
        {
            return new MikroTikServerDeleteResult(false, "اختر خادماً آخر غير الخادم المراد حذفه.");
        }

        bool sourceOk = await _db.MikroTikServers.AnyAsync(
            s => s.Id == sourceServerId && s.NetworkId == networkId, cancellationToken);
        bool targetOk = await _db.MikroTikServers.AnyAsync(
            s => s.Id == targetServerId && s.NetworkId == networkId, cancellationToken);
        if (!sourceOk || !targetOk)
        {
            return new MikroTikServerDeleteResult(false, "الخادم المصدر أو الهدف غير موجود في هذه الشبكة.");
        }

        List<Profile> sourceProfiles = await _db.Profiles
            .Where(p => p.MikroTikServerId == sourceServerId)
            .ToListAsync(cancellationToken);
        if (sourceProfiles.Count == 0)
        {
            return new MikroTikServerDeleteResult(true, null);
        }

        List<int> sourceProfileIds = sourceProfiles.Select(p => p.Id).ToList();
        List<Client> clients = await _db.Clients
            .Where(c => sourceProfileIds.Contains(c.ProfileId))
            .ToListAsync(cancellationToken);
        if (clients.Count == 0)
        {
            return new MikroTikServerDeleteResult(true, null);
        }

        List<Profile> targetProfiles = await _db.Profiles
            .Where(p => p.MikroTikServerId == targetServerId)
            .ToListAsync(cancellationToken);

        Dictionary<int, Profile> mapped = new();
        foreach (Profile source in sourceProfiles)
        {
            Profile? match = null;
            if (source.CompanyProfileCatalogId is int catalogId && catalogId > 0)
            {
                match = targetProfiles.FirstOrDefault(p => p.CompanyProfileCatalogId == catalogId);
            }

            match ??= targetProfiles.FirstOrDefault(p =>
                string.Equals(p.Name, source.Name, StringComparison.OrdinalIgnoreCase));

            if (match is null)
            {
                match = CloneProfileForServer(source, targetServerId);
                _db.Profiles.Add(match);
                targetProfiles.Add(match);
            }

            mapped[source.Id] = match;
        }

        await _db.SaveChangesAsync(cancellationToken);

        DateTime now = DateTime.Now;
        foreach (Client client in clients)
        {
            if (!mapped.TryGetValue(client.ProfileId, out Profile? target))
            {
                continue;
            }

            client.ProfileId = target.Id;
            client.ProfileName = target.Name;
            client.LastUpdated = now;
        }

        await _db.SaveChangesAsync(cancellationToken);
        return new MikroTikServerDeleteResult(true, null);
    }

    public async Task<MikroTikServerDeleteResult> DeleteAsync(
        int serverId,
        int networkId,
        CancellationToken cancellationToken = default)
    {
        MikroTikServer? server = await _db.MikroTikServers
            .FirstOrDefaultAsync(s => s.Id == serverId && s.NetworkId == networkId, cancellationToken);
        if (server == null)
        {
            return new MikroTikServerDeleteResult(false, "الخادم غير موجود أو لا يتبع هذه الشبكة.");
        }

        int sectorCount = await _db.Sectors.CountAsync(s => s.MikroTikServerId == serverId, cancellationToken);
        int clientCount = await _db.Clients.CountAsync(
            c => c.MikroTikServerId == serverId || c.ActiveServingServerId == serverId,
            cancellationToken);
        List<int> profileIds = await _db.Profiles
            .Where(p => p.MikroTikServerId == serverId)
            .Select(p => p.Id)
            .ToListAsync(cancellationToken);
        int clientsOnServerProfiles = profileIds.Count == 0
            ? 0
            : await _db.Clients.CountAsync(c => profileIds.Contains(c.ProfileId), cancellationToken);

        if (sectorCount > 0 || clientCount > 0 || clientsOnServerProfiles > 0)
        {
            List<string> parts = [];
            if (sectorCount > 0)
            {
                parts.Add($"{sectorCount} قطاع");
            }

            if (clientCount > 0)
            {
                parts.Add($"{clientCount} مشترك");
            }

            if (clientsOnServerProfiles > 0 && clientCount == 0)
            {
                parts.Add($"{clientsOnServerProfiles} مشترك على باقات هذا الخادم");
            }

            return new MikroTikServerDeleteResult(
                false,
                "لا يمكن حذف هذا الخادم لأنه مرتبط بـ: " + string.Join("، ", parts) +
                ". انقل أو احذف هذه الارتباطات أولاً.");
        }

        IDbContextTransaction? tx = _db.Database.IsRelational()
            ? await _db.Database.BeginTransactionAsync(cancellationToken)
            : null;

        try
        {
            await DeleteRowsAsync(
                _db.ClientServerPresences.IgnoreQueryFilters().Where(p => p.MikroTikServerId == serverId),
                cancellationToken);

            List<SectorRadioMetricSample> radioSamples = await _db.SectorRadioMetricSamples
                .Where(s => s.MikroTikServerId == serverId)
                .ToListAsync(cancellationToken);
            foreach (SectorRadioMetricSample sample in radioSamples)
            {
                sample.MikroTikServerId = null;
            }

            await DeleteRowsAsync(_db.MikroTikInterfaceTrafficSamples.Where(s => s.MikroTikServerId == serverId), cancellationToken);
            await DeleteRowsAsync(_db.MikroTikInterfaceCatalogEntries.Where(s => s.MikroTikServerId == serverId), cancellationToken);
            await DeleteRowsAsync(_db.MikroTikServerTrafficSamples.Where(s => s.MikroTikServerId == serverId), cancellationToken);

            if (profileIds.Count > 0)
            {
                await DeleteRowsAsync(
                    _db.ProfilePriceHistories.Where(h => profileIds.Contains(h.ProfileId)),
                    cancellationToken);
                await DeleteRowsAsync(_db.Profiles.Where(p => p.MikroTikServerId == serverId), cancellationToken);
            }

            _db.MikroTikServers.Remove(server);
            await _db.SaveChangesAsync(cancellationToken);

            if (tx != null)
            {
                await tx.CommitAsync(cancellationToken);
            }

            return new MikroTikServerDeleteResult(true, null);
        }
        catch (DbUpdateException)
        {
            if (tx != null)
            {
                await tx.RollbackAsync(cancellationToken);
            }

            return new MikroTikServerDeleteResult(
                false,
                "تعذر حذف الخادم لارتباطه بسجلات أخرى في النظام. أزل القطاعات والمشتركين والباقات المرتبطة ثم أعد المحاولة.");
        }
        finally
        {
            if (tx != null)
            {
                await tx.DisposeAsync();
            }
        }
    }

    private static Profile CloneProfileForServer(Profile source, int targetServerId) =>
        new()
        {
            Name = source.Name,
            Description = source.Description,
            Type = source.Type,
            BillingCycle = source.BillingCycle,
            Price = source.Price,
            VATPercentage = source.VATPercentage,
            DownloadSpeed = source.DownloadSpeed > 0 ? source.DownloadSpeed : 1,
            DownloadSpeedUnit = source.DownloadSpeedUnit,
            UploadSpeed = source.UploadSpeed,
            UploadSpeedUnit = source.UploadSpeedUnit,
            DataLimit = source.DataLimit,
            TimeLimit = source.TimeLimit,
            IPTVDevices = source.IPTVDevices,
            IsDataCapped = source.IsDataCapped,
            IsTimeCapped = source.IsTimeCapped,
            MaxUsers = source.MaxUsers,
            MinDevices = source.MinDevices,
            MaxDevices = source.MaxDevices,
            AllowedPorts = source.AllowedPorts,
            AllowedAddresses = source.AllowedAddresses,
            Features = source.Features,
            IsActive = source.IsActive,
            IsForNewClients = source.IsForNewClients,
            IsVisibleToSubscriber = source.IsVisibleToSubscriber,
            DisplayOrder = source.DisplayOrder,
            MikroTikLocalAddress = source.MikroTikLocalAddress,
            MikroTikRemoteAddress = source.MikroTikRemoteAddress,
            MikroTikRateLimit = source.MikroTikRateLimit,
            MikroTikOnlyOne = source.MikroTikOnlyOne,
            MikroTikService = source.MikroTikService,
            CompanyProfileCatalogId = source.CompanyProfileCatalogId,
            NetworkId = source.NetworkId,
            MikroTikServerId = targetServerId,
            IsSyncedWithMikroTik = false,
            CreatedDate = DateTime.Now,
            UpdatedDate = DateTime.Now
        };

    private async Task DeleteRowsAsync<TEntity>(IQueryable<TEntity> query, CancellationToken cancellationToken)
        where TEntity : class
    {
        if (_db.Database.IsRelational())
        {
            await query.ExecuteDeleteAsync(cancellationToken);
            return;
        }

        List<TEntity> rows = await query.ToListAsync(cancellationToken);
        if (rows.Count > 0)
        {
            _db.Set<TEntity>().RemoveRange(rows);
        }
    }
}
