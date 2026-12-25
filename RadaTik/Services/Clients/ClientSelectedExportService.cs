using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Domain.Common;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Services.Reports;

namespace RadaTik.Services.Clients;

public sealed class ClientSelectedExportService(ApplicationDbContext context)
    : ApplicationServiceBase(context), IClientSelectedExportService
{
    private static readonly string[] ExportColumnKeys =
    [
        "name", "sid", "username", "phone", "profile", "status", "expiration",
        "joinDate", "address", "receiver", "network", "mac", "vip"
    ];

    public async Task<(string? Error, SelectedClientsExportViewModel? Model)> BuildSelectedExportAsync(
        int networkId,
        IReadOnlyList<int> clientIds,
        CancellationToken ct = default)
    {
        List<int> ids = (clientIds ?? Array.Empty<int>())
            .Where(id => id > 0)
            .Distinct()
            .Take(5000)
            .ToList();
        if (ids.Count == 0)
        {
            return ("حدد مشتركاً واحداً على الأقل للتصدير.", null);
        }

        List<int> scopeNetworkIds = await PricingChargeHelper.GetCompanyScopeNetworkIdsForSelectedAsync(
            Db,
            networkId,
            ct);

        List<Client> clients = await Db.Clients
            .AsNoTracking()
            .Include(c => c.Profile)
            .Include(c => c.Receiver)
            .Include(c => c.Network)
            .Include(c => c.MikroTikServer)
            .Where(c =>
                ids.Contains(c.Id)
                && c.NetworkId.HasValue
                && scopeNetworkIds.Contains(c.NetworkId.Value))
            .ToListAsync(ct);

        Dictionary<int, int> order = ids
            .Select((id, index) => (id, index))
            .ToDictionary(x => x.id, x => x.index);
        clients = clients
            .OrderBy(c => order.TryGetValue(c.Id, out int i) ? i : int.MaxValue)
            .ThenBy(c => c.Name)
            .ToList();

        if (clients.Count == 0)
        {
            return ("لم يُعثر على المشتركين المحددين ضمن شبكتك.", null);
        }

        (string[] headers, List<IReadOnlyList<string>> rows) =
            SubscriberReportColumns.Build(clients, ExportColumnKeys);

        string[] extendedHeaders = headers
            .Concat(["السيرفر", "آخر ظهور (UTC)", "الرصيد"])
            .ToArray();
        List<IReadOnlyList<string>> extendedRows = [];
        for (int i = 0; i < clients.Count; i++)
        {
            Client client = clients[i];
            List<string> row = rows[i].ToList();
            row.Add(client.MikroTikServer?.Name ?? "—");
            row.Add(client.LastSeenOnlineUtc?.ToString("yyyy/MM/dd HH:mm") ?? "—");
            row.Add(client.Balance.ToString("N0"));
            extendedRows.Add(row);
        }

        string companyName = await Db.Networks.AsNoTracking()
            .Where(n => n.Id == networkId)
            .Select(n => n.Name)
            .FirstOrDefaultAsync(ct) ?? "";

        return (null, new SelectedClientsExportViewModel
        {
            CompanyName = companyName,
            Title = "المشتركون المحددون",
            GeneratedAtLabel = DateTime.Now.ToString("yyyy/MM/dd HH:mm"),
            Headers = extendedHeaders,
            Rows = extendedRows
        });
    }
}
