using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.ViewModels.MikroTikServers;

namespace RadaTik.Services.Traffic;

public sealed class TrafficAlertSettingsService : ITrafficAlertSettingsService
{
    private readonly ApplicationDbContext _db;
    private readonly TrafficAlertThresholdPolicy _policy;

    public TrafficAlertSettingsService(ApplicationDbContext db, TrafficAlertThresholdPolicy policy)
    {
        _db = db;
        _policy = policy;
    }

    public async Task<TrafficAlertSettingsViewModel?> GetAsync(
        int serverId,
        int networkId,
        CancellationToken cancellationToken = default)
    {
        MikroTikServer? server = await _db.MikroTikServers.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == serverId && s.NetworkId == networkId, cancellationToken);

        if (server is null)
        {
            return null;
        }

        List<MikroTikInterfaceCatalogEntry> interfaces = await _db.MikroTikInterfaceCatalogEntries.AsNoTracking()
            .Where(e => e.MikroTikServerId == serverId && e.NetworkId == networkId)
            .OrderByDescending(e => e.TrafficAlertEnabled)
            .ThenBy(e => e.InterfaceName)
            .ToListAsync(cancellationToken);

        (double defaultRx, double defaultTx) = _policy.PlatformDefaultsMbps;

        return new TrafficAlertSettingsViewModel
        {
            ServerId = server.Id,
            ServerName = server.Name,
            Host = server.Host,
            DefaultRxWarnMbps = defaultRx,
            DefaultTxWarnMbps = defaultTx,
            ServerAlertEnabled = server.TrafficAlertEnabled,
            ServerRxWarnMbps = server.TrafficAlertRxWarnMbps,
            ServerTxWarnMbps = server.TrafficAlertTxWarnMbps,
            Interfaces = interfaces.Select(e => new InterfaceTrafficAlertRowViewModel
            {
                CatalogEntryId = e.Id,
                InterfaceName = e.InterfaceName,
                Type = e.Type,
                Running = e.Running,
                AlertEnabled = e.TrafficAlertEnabled,
                RxWarnMbps = e.TrafficAlertRxWarnMbps,
                TxWarnMbps = e.TrafficAlertTxWarnMbps,
            }).ToList(),
        };
    }

    public async Task<TrafficAlertSettingsSaveResult> SaveAsync(
        TrafficAlertSettingsViewModel model,
        int networkId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);

        if (!TryNormalizeServerThresholds(model, out string? serverError))
        {
            return TrafficAlertSettingsSaveResult.Fail(serverError!);
        }

        MikroTikServer? server = await _db.MikroTikServers
            .FirstOrDefaultAsync(s => s.Id == model.ServerId && s.NetworkId == networkId, cancellationToken);

        if (server is null)
        {
            return TrafficAlertSettingsSaveResult.Fail("الخادم غير موجود أو لا يتبع شبكتك الحالية.");
        }

        server.TrafficAlertEnabled = model.ServerAlertEnabled;
        server.TrafficAlertRxWarnMbps = model.ServerRxWarnMbps;
        server.TrafficAlertTxWarnMbps = model.ServerTxWarnMbps;
        server.UpdatedAt = DateTime.Now;

        List<MikroTikInterfaceCatalogEntry> catalog = await _db.MikroTikInterfaceCatalogEntries
            .Where(e => e.MikroTikServerId == server.Id && e.NetworkId == networkId)
            .ToListAsync(cancellationToken);

        Dictionary<long, MikroTikInterfaceCatalogEntry> byId = catalog.ToDictionary(e => e.Id);
        HashSet<long> seen = new();

        foreach (InterfaceTrafficAlertRowViewModel row in model.Interfaces ?? Enumerable.Empty<InterfaceTrafficAlertRowViewModel>())
        {
            if (!byId.TryGetValue(row.CatalogEntryId, out MikroTikInterfaceCatalogEntry? entry))
            {
                continue;
            }

            if (!TryNormalizeInterfaceThresholds(row, out string? ifaceError))
            {
                return TrafficAlertSettingsSaveResult.Fail($"{entry.InterfaceName}: {ifaceError}");
            }

            entry.TrafficAlertEnabled = row.AlertEnabled;
            entry.TrafficAlertRxWarnMbps = row.RxWarnMbps;
            entry.TrafficAlertTxWarnMbps = row.TxWarnMbps;
            seen.Add(entry.Id);
        }

        // Rows omitted from the form keep prior values; disabled rows that were submitted clear cleanly.
        foreach (MikroTikInterfaceCatalogEntry entry in catalog.Where(e => !seen.Contains(e.Id)))
        {
            _ = entry;
        }

        await _db.SaveChangesAsync(cancellationToken);
        return TrafficAlertSettingsSaveResult.Ok();
    }

    private static bool TryNormalizeServerThresholds(TrafficAlertSettingsViewModel model, out string? error)
    {
        error = null;
        model.ServerRxWarnMbps = NormalizeOptionalMbps(model.ServerRxWarnMbps);
        model.ServerTxWarnMbps = NormalizeOptionalMbps(model.ServerTxWarnMbps);

        if (model.ServerAlertEnabled
            && model.ServerRxWarnMbps is null
            && model.ServerTxWarnMbps is null)
        {
            // Allowed: inherit platform defaults.
            return true;
        }

        if (model.ServerRxWarnMbps is { } rx && (rx < 0.1d || rx > 100_000d))
        {
            error = "عتبة RX للسيرفر خارج النطاق المسموح.";
            return false;
        }

        if (model.ServerTxWarnMbps is { } tx && (tx < 0.1d || tx > 100_000d))
        {
            error = "عتبة TX للسيرفر خارج النطاق المسموح.";
            return false;
        }

        return true;
    }

    private static bool TryNormalizeInterfaceThresholds(InterfaceTrafficAlertRowViewModel row, out string? error)
    {
        error = null;
        row.RxWarnMbps = NormalizeOptionalMbps(row.RxWarnMbps);
        row.TxWarnMbps = NormalizeOptionalMbps(row.TxWarnMbps);

        if (!row.AlertEnabled)
        {
            // Keep optional custom numbers even when disabled so re-enable restores intent.
            return true;
        }

        if (row.RxWarnMbps is { } rx && (rx < 0.1d || rx > 100_000d))
        {
            error = "عتبة RX خارج النطاق المسموح.";
            return false;
        }

        if (row.TxWarnMbps is { } tx && (tx < 0.1d || tx > 100_000d))
        {
            error = "عتبة TX خارج النطاق المسموح.";
            return false;
        }

        return true;
    }

    private static double? NormalizeOptionalMbps(double? value)
    {
        if (value is null)
        {
            return null;
        }

        if (double.IsNaN(value.Value) || double.IsInfinity(value.Value) || value.Value <= 0d)
        {
            return null;
        }

        return Math.Round(value.Value, 2, MidpointRounding.AwayFromZero);
    }
}
