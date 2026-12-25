using Microsoft.EntityFrameworkCore;
using RadaTik.Areas.CompanyAdmin.ViewModels;
using RadaTik.Data;
using RadaTik.Domain.Dashboard;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Services;
using RadaTik.Services.Clients;

namespace RadaTik.Services.Dashboard;

public sealed class CompanyAdminDashboardQueryService(ApplicationDbContext context)
    : ICompanyAdminDashboardQueryService
{
    private readonly ApplicationDbContext _context = context;

    public async Task<CompanyAdminDashboardSnapshot> GetIndexSnapshotAsync(
        int networkId,
        CancellationToken ct = default)
    {
        int totalClients = await _context.Clients.CountAsync(c => c.NetworkId == networkId, ct);
        int activeClients = await _context.Clients.CountAsync(c => c.IsActive && c.NetworkId == networkId, ct);
        int inactiveClients = NetworkDashboardMetricsRules.InactiveCount(totalClients, activeClients);

        int totalSectors = await _context.Sectors.CountAsync(s => s.NetworkId == networkId, ct);
        int activeSectors = await _context.Sectors.CountAsync(s => s.IsActive && s.NetworkId == networkId, ct);

        int totalReceivers = await _context.Receivers.CountAsync(r => r.NetworkId == networkId, ct);
        int activeReceivers = await _context.Receivers.CountAsync(r => r.IsActive && r.NetworkId == networkId, ct);

        int totalServers = await _context.MikroTikServers.CountAsync(s => s.NetworkId == networkId, ct);
        int activeServers = await _context.MikroTikServers.CountAsync(s => s.IsActive && s.NetworkId == networkId, ct);

        DateTime today = AppClock.Today;
        int expiredSubscriptions = await _context.Clients
            .CountAsync(
                c => c.NetworkId == networkId
                     && c.AccountExpirationDate.HasValue
                     && c.AccountExpirationDate.Value.Date < today,
                ct);

        int expiringInWeek = await _context.Clients
            .CountAsync(
                c => c.NetworkId == networkId
                     && c.AccountExpirationDate.HasValue
                     && c.AccountExpirationDate.Value.Date >= today
                     && c.AccountExpirationDate.Value.Date <= today.AddDays(7),
                ct);

        IQueryable<MaintenanceRequest> networkMaintenance = MaintenanceQueueRules.ForNetwork(
            _context.MaintenanceRequests.AsNoTracking(),
            networkId);
        int overdueMaintenanceCount = await MaintenanceQueueRules
            .WhereOverdue(networkMaintenance, today)
            .CountAsync(ct);
        int unassignedMaintenanceCount = await MaintenanceQueueRules
            .WhereUnassigned(networkMaintenance)
            .CountAsync(ct);

        List<Client> openInstallClients = await _context.Clients.AsNoTracking()
            .Where(c => c.NetworkId == networkId
                && _context.SubscriberInstallationInvoices.Any(i =>
                    i.ClientId == c.Id
                    && i.Kind == SubscriberInstallationInvoiceKind.InitialSetup
                    && (i.Status == SubscriberInstallationInvoiceStatus.Draft
                        || i.Status == SubscriberInstallationInvoiceStatus.PendingWalletPayment
                        || i.Status == SubscriberInstallationInvoiceStatus.PartiallyPaid)))
            .ToListAsync(ct);

        int overdueInstallationCount = openInstallClients.Count(c =>
            ClientInstallationTaskRules.ResolveDueDate(c).Date < today);

        List<CompanyAdminDashboardRecentClient> recentClients = await _context.Clients
            .Where(c => c.NetworkId == networkId)
            .OrderByDescending(c => c.CreatedDate)
            .Take(5)
            .Select(c => new CompanyAdminDashboardRecentClient(c.Id, c.Name, c.UserName, c.IsActive, c.CreatedDate))
            .ToListAsync(ct);

        List<PlanUsageSlice> planSlices = (await _context.Clients
                .AsNoTracking()
                .Where(c => c.NetworkId == networkId)
                .Select(c => new
                {
                    PlanName = c.Profile != null ? c.Profile.Name : c.ProfileName,
                    SectorId = c.Receiver != null ? (int?)c.Receiver.SectorId : null,
                    SectorName = c.Receiver != null && c.Receiver.Sector != null ? c.Receiver.Sector.Name : null,
                    c.IsActive
                })
                .ToListAsync(ct))
            .GroupBy(c => new { c.PlanName, c.SectorId, c.SectorName, c.IsActive })
            .Select(g => new PlanUsageSlice(g.Key.PlanName, g.Key.SectorId, g.Key.SectorName, g.Key.IsActive, g.Count()))
            .ToList();

        List<PlanUsageProfile> planProfiles = await _context.Profiles
            .AsNoTracking()
            .Where(p => p.NetworkId == networkId)
            .Select(p => new PlanUsageProfile(
                p.Name,
                p.DownloadSpeed,
                p.DownloadSpeedUnit,
                p.UploadSpeed,
                p.UploadSpeedUnit,
                p.Price,
                p.BillingCycle,
                p.IsActive))
            .ToListAsync(ct);

        PlanUsageFlow planUsage = PlanUsageFlowBuilder.Build(totalClients, planSlices, planProfiles);

        DateTime startOfMonth = new(today.Year, today.Month, 1);
        int newClientsThisMonth = await _context.Clients
            .CountAsync(c => c.NetworkId == networkId && c.CreatedDate >= startOfMonth, ct);

        DateTime startOfLastMonth = startOfMonth.AddMonths(-1);
        int newClientsLastMonth = await _context.Clients
            .CountAsync(
                c => c.NetworkId == networkId
                     && c.CreatedDate >= startOfLastMonth
                     && c.CreatedDate < startOfMonth,
                ct);

        double clientsChangePercent = NetworkDashboardMetricsRules.ClientsChangePercent(
            newClientsThisMonth,
            newClientsLastMonth);

        return new CompanyAdminDashboardSnapshot
        {
            TotalClients = totalClients,
            ActiveClients = activeClients,
            InactiveClients = inactiveClients,
            TotalSectors = totalSectors,
            ActiveSectors = activeSectors,
            TotalReceivers = totalReceivers,
            ActiveReceivers = activeReceivers,
            TotalServers = totalServers,
            ActiveServers = activeServers,
            ExpiredSubscriptions = expiredSubscriptions,
            ExpiringInWeek = expiringInWeek,
            RecentClients = recentClients,
            PlanUsage = planUsage,
            NewClientsThisMonth = newClientsThisMonth,
            ClientsChangePercent = clientsChangePercent,
            OverdueMaintenanceCount = overdueMaintenanceCount,
            UnassignedMaintenanceCount = unassignedMaintenanceCount,
            OverdueInstallationCount = overdueInstallationCount
        };
    }

    public async Task<CompanyAdminOperationsSnapshot> GetOperationsSnapshotAsync(
        int networkId,
        CancellationToken ct = default)
    {
        DateTime today = AppClock.Today;
        int expiredSubscriptions = await _context.Clients
            .CountAsync(
                c => c.NetworkId == networkId
                     && c.AccountExpirationDate.HasValue
                     && c.AccountExpirationDate.Value.Date < today,
                ct);
        int expiringInWeek = await _context.Clients
            .CountAsync(
                c => c.NetworkId == networkId
                     && c.AccountExpirationDate.HasValue
                     && c.AccountExpirationDate.Value.Date >= today
                     && c.AccountExpirationDate.Value.Date <= today.AddDays(7),
                ct);

        Network? selectedNetwork = await _context.Networks.AsNoTracking()
            .FirstOrDefaultAsync(n => n.Id == networkId, ct);
        int companyNetworkId = selectedNetwork?.ParentNetworkId ?? networkId;
        List<int> companyScope = await PricingChargeHelper.GetCompanyScopeNetworkIdsAsync(_context, companyNetworkId);

        int pendingRequests = await _context.MaintenanceRequests.AsNoTracking()
            .CountAsync(
                r => r.Status == MaintenanceRequestStatus.Pending
                     && r.Client != null
                     && r.Client.NetworkId == networkId,
                ct);
        pendingRequests += await _context.SpeedChangeRequests.AsNoTracking()
            .CountAsync(
                r => r.Status == SpeedChangeRequestStatus.Pending
                     && r.Client != null
                     && r.Client.NetworkId == networkId,
                ct);

        int pendingEmployeeApprovals = await _context.NetworkServiceRequests.AsNoTracking()
            .CountAsync(
                r => companyScope.Contains(r.NetworkId)
                     && r.Status == NetworkServiceRequestStatus.Pending
                     && ((r.Notes != null && r.Notes.StartsWith("EMP_REQ:"))
                         || (r.Notes != null && r.Notes.Contains("SECTOR_CREATE_PENDING:"))),
                ct);

        int pendingRenewalRequests = await _context.CollectionPointRenewalRequests.AsNoTracking()
            .CountAsync(
                r => r.NetworkId == networkId && r.Status == CollectionPointRenewalStatus.Pending,
                ct);

        int pendingClientTopUps = await _context.ClientWalletTopUpRequests.AsNoTracking()
            .CountAsync(
                r => companyScope.Contains(r.NetworkId)
                     && r.Status == ClientWalletTopUpRequestStatus.Pending,
                ct);

        return new CompanyAdminOperationsSnapshot
        {
            ExpiredSubscriptions = expiredSubscriptions,
            ExpiringInWeek = expiringInWeek,
            PendingRequests = pendingRequests,
            PendingEmployeeApprovals = pendingEmployeeApprovals,
            PendingRenewalRequests = pendingRenewalRequests,
            PendingClientTopUps = pendingClientTopUps
        };
    }
}
