using Microsoft.EntityFrameworkCore;
using RadaTik.Controllers;
using RadaTik.Data;
using RadaTik.Models;

namespace RadaTik.Services.SystemAdmin;

public sealed class SystemAdminDashboardQueryService(ApplicationDbContext context)
    : ISystemAdminDashboardQueryService
{
    private readonly ApplicationDbContext _context = context;

    public async Task<SystemAdminDashboardStats> GetDashboardStatsAsync(CancellationToken ct = default)
    {
        Dictionary<int, string> networkNames = await _context.Networks
            .ToDictionaryAsync(n => n.Id, n => n.Name ?? "", ct);
        Dictionary<int, string> serverNames = await _context.MikroTikServers
            .ToDictionaryAsync(s => s.Id, s => s.Name ?? "", ct);

        // الشركات = شبكات رئيسية (بدون والد)
        List<Network> companies = await _context.Networks
            .Where(n => n.ParentNetworkId == null)
            .ToListAsync(ct);
        List<Network> mainNetworks = companies;
        List<Network> subNetworks = await _context.Networks
            .Where(n => n.ParentNetworkId != null)
            .ToListAsync(ct);

        // العملاء
        List<Client> allClients = await _context.Clients
            .Include(c => c.Network)
            .Include(c => c.MikroTikServer)
            .Include(c => c.Receiver)
            .ToListAsync(ct);

        // العملاء لكل شركة (الشبكة الرئيسية = الشركة)
        List<StatRowItem> clientCountByCompany = [];
        foreach (Network? c in companies)
        {
            List<int> networkIds = await _context.Networks
                .Where(n => n.ParentNetworkId == c.Id || n.Id == c.Id)
                .Select(n => n.Id)
                .ToListAsync(ct);
            int count = allClients.Count(cl => cl.NetworkId.HasValue && networkIds.Contains(cl.NetworkId.Value));
            clientCountByCompany.Add(new StatRowItem { Id = c.Id, Name = c.Name ?? "", Count = count });
        }

        // العملاء لكل شبكة
        List<NetworkIdCountRow> clientCountByNetwork = await _context.Clients
            .Where(c => c.NetworkId != null)
            .GroupBy(c => c.NetworkId!.Value)
            .Select(g => new NetworkIdCountRow(g.Key, g.Count()))
            .ToListAsync(ct);

        // العملاء لكل سيرفر
        List<ServerIdCountRow> clientCountByServer = await _context.Clients
            .Where(c => c.MikroTikServerId != null)
            .GroupBy(c => c.MikroTikServerId!.Value)
            .Select(g => new ServerIdCountRow(g.Key, g.Count()))
            .ToListAsync(ct);

        // العملاء لكل قطاع (مرسل) - عبر المستقبلات التابعة للقطاع
        List<int> sectorIds = await _context.Sectors.Select(s => s.Id).ToListAsync(ct);
        List<StatRowItem> clientCountBySector = [];
        foreach (int sid in sectorIds)
        {
            List<int> receiverIds = await _context.Receivers
                .Where(r => r.SectorId == sid)
                .Select(r => r.Id)
                .ToListAsync(ct);
            int count = allClients.Count(c => c.ReceiverId.HasValue && receiverIds.Contains(c.ReceiverId.Value));
            Sector? sector = await _context.Sectors.FindAsync([sid], ct);
            clientCountBySector.Add(new StatRowItem { Id = sid, Name = sector?.Name ?? "", Count = count });
        }

        // العملاء لكل مستقبل
        List<ReceiverIdCountRow> clientCountByReceiver = await _context.Clients
            .Where(c => c.ReceiverId != null)
            .GroupBy(c => c.ReceiverId!.Value)
            .Select(g => new ReceiverIdCountRow(g.Key, g.Count()))
            .ToListAsync(ct);
        Dictionary<int, string> receiverNames = await _context.Receivers
            .Where(r => clientCountByReceiver.Select(x => x.ReceiverId).Contains(r.Id))
            .ToDictionaryAsync(r => r.Id, r => r.Name ?? "", ct);

        // القطاعات (المرسلات)
        List<Sector> allSectors = await _context.Sectors
            .Include(s => s.Network)
            .Include(s => s.MikroTikServer)
            .ToListAsync(ct);

        List<StatRowItem> sectorCountByCompany = [];
        foreach (Network? c in companies)
        {
            List<int> networkIds = await _context.Networks
                .Where(n => n.ParentNetworkId == c.Id || n.Id == c.Id)
                .Select(n => n.Id)
                .ToListAsync(ct);
            int count = allSectors.Count(s => s.NetworkId.HasValue && networkIds.Contains(s.NetworkId.Value));
            sectorCountByCompany.Add(new StatRowItem { Id = c.Id, Name = c.Name ?? "", Count = count });
        }

        List<NetworkIdCountRow> sectorCountByNetwork = await _context.Sectors
            .Where(s => s.NetworkId != null)
            .GroupBy(s => s.NetworkId!.Value)
            .Select(g => new NetworkIdCountRow(g.Key, g.Count()))
            .ToListAsync(ct);

        List<ServerIdCountRow> sectorCountByServer = await _context.Sectors
            .GroupBy(s => s.MikroTikServerId)
            .Select(g => new ServerIdCountRow(g.Key, g.Count()))
            .ToListAsync(ct);

        // المستقبلات
        List<Receiver> allReceivers = await _context.Receivers
            .Include(r => r.Network)
            .Include(r => r.Sector)
            .ToListAsync(ct);

        List<StatRowItem> receiverCountByCompany = [];
        foreach (Network? c in companies)
        {
            List<int> networkIds = await _context.Networks
                .Where(n => n.ParentNetworkId == c.Id || n.Id == c.Id)
                .Select(n => n.Id)
                .ToListAsync(ct);
            int count = allReceivers.Count(r => r.NetworkId.HasValue && networkIds.Contains(r.NetworkId.Value));
            receiverCountByCompany.Add(new StatRowItem { Id = c.Id, Name = c.Name ?? "", Count = count });
        }

        List<NetworkIdCountRow> receiverCountByNetwork = await _context.Receivers
            .Where(r => r.NetworkId != null)
            .GroupBy(r => r.NetworkId!.Value)
            .Select(g => new NetworkIdCountRow(g.Key, g.Count()))
            .ToListAsync(ct);

        List<ServerIdCountRow> receiverCountByServerGrouped = await _context.Receivers
            .Include(r => r.Sector)
            .Where(r => r.Sector != null)
            .GroupBy(r => r.Sector!.MikroTikServerId)
            .Select(g => new ServerIdCountRow(g.Key, g.Count()))
            .ToListAsync(ct);

        List<SectorIdCountRow> receiverCountBySector = await _context.Receivers
            .GroupBy(r => r.SectorId)
            .Select(g => new SectorIdCountRow(g.Key, g.Count()))
            .ToListAsync(ct);
        Dictionary<int, string> sectorNames = await _context.Sectors
            .Where(s => receiverCountBySector.Select(x => x.SectorId).Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, s => s.Name ?? "", ct);

        // السيرفرات
        List<MikroTikServer> allServers = await _context.MikroTikServers.ToListAsync(ct);

        List<StatRowItem> serverCountByCompany = [];
        foreach (Network? c in companies)
        {
            List<int> networkIds = await _context.Networks
                .Where(n => n.ParentNetworkId == c.Id || n.Id == c.Id)
                .Select(n => n.Id)
                .ToListAsync(ct);

            int count = allServers.Count(s => s.NetworkId.HasValue && networkIds.Contains(s.NetworkId.Value));
            serverCountByCompany.Add(new StatRowItem { Id = c.Id, Name = c.Name ?? "", Count = count });
        }

        List<CompanyDashboardRow> overview = [];
        foreach (Network company in companies)
        {
            List<int> networkIds = await _context.Networks
                .Where(n => n.ParentNetworkId == company.Id || n.Id == company.Id)
                .Select(n => n.Id)
                .ToListAsync(ct);

            overview.Add(new CompanyDashboardRow
            {
                Id = company.Id,
                Name = company.Name ?? "",
                Status = company.Status,
                Balance = company.Balance,
                SubNetworks = Math.Max(0, networkIds.Count - 1),
                Clients = allClients.Count(cl => cl.NetworkId.HasValue && networkIds.Contains(cl.NetworkId.Value)),
                Sectors = allSectors.Count(s => s.NetworkId.HasValue && networkIds.Contains(s.NetworkId.Value)),
                Servers = allServers.Count(s => s.NetworkId.HasValue && networkIds.Contains(s.NetworkId.Value)),
                Receivers = allReceivers.Count(r => r.NetworkId.HasValue && networkIds.Contains(r.NetworkId.Value))
            });
        }

        return new SystemAdminDashboardStats
        {
            TotalCompanies = mainNetworks.Count,
            TotalMainNetworks = mainNetworks.Count,
            TotalSubNetworks = subNetworks.Count,
            TotalClients = allClients.Count,
            TotalSectors = allSectors.Count,
            TotalReceivers = allReceivers.Count,
            TotalServers = allServers.Count,
            ActiveCompanies = companies.Count(c => c.Status == NetworkStatus.Active),
            FrozenCompanies = companies.Count(c => c.Status == NetworkStatus.Inactive),
            UnderConstructionCompanies = companies.Count(c => c.Status == NetworkStatus.UnderConstruction),
            ClientCountByCompany = clientCountByCompany,
            ClientCountByNetwork = clientCountByNetwork
                .Select(x => new StatRowItem { Id = x.NetworkId, Name = networkNames.GetValueOrDefault(x.NetworkId, ""), Count = x.Count })
                .ToList(),
            ClientCountByServer = clientCountByServer
                .Select(x => new StatRowItem { Id = x.ServerId, Name = serverNames.GetValueOrDefault(x.ServerId, ""), Count = x.Count })
                .ToList(),
            ClientCountBySector = clientCountBySector,
            ClientCountByReceiver = clientCountByReceiver
                .Select(x => new StatRowItem { Id = x.ReceiverId, Name = receiverNames.GetValueOrDefault(x.ReceiverId, ""), Count = x.Count })
                .ToList(),
            SectorCountByCompany = sectorCountByCompany,
            SectorCountByNetwork = sectorCountByNetwork
                .Select(x => new StatRowItem { Id = x.NetworkId, Name = networkNames.GetValueOrDefault(x.NetworkId, ""), Count = x.Count })
                .ToList(),
            SectorCountByServer = sectorCountByServer
                .Select(x => new StatRowItem { Id = x.ServerId, Name = serverNames.GetValueOrDefault(x.ServerId, ""), Count = x.Count })
                .ToList(),
            ReceiverCountByCompany = receiverCountByCompany,
            ReceiverCountByNetwork = receiverCountByNetwork
                .Select(x => new StatRowItem { Id = x.NetworkId, Name = networkNames.GetValueOrDefault(x.NetworkId, ""), Count = x.Count })
                .ToList(),
            ReceiverCountByServer = receiverCountByServerGrouped
                .Select(x => new StatRowItem { Id = x.ServerId, Name = serverNames.GetValueOrDefault(x.ServerId, ""), Count = x.Count })
                .ToList(),
            ReceiverCountBySector = receiverCountBySector
                .Select(x => new StatRowItem { Id = x.SectorId, Name = sectorNames.GetValueOrDefault(x.SectorId, ""), Count = x.Count })
                .ToList(),
            ServerCountByCompany = serverCountByCompany,
            CompanyOverview = overview
        };
    }
}
