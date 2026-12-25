using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RadaTik.Models;
using RadaTik.Services.SystemAdmin;

namespace RadaTik.Controllers
{
    public partial class SystemAdminController
    {
        /// <summary>
        /// تحميل إحصائيات لوحة التحكم الكاملة
        /// </summary>
        private async Task LoadDashboardStats()
        {
            ViewData["Title"] = "لوحة تحكم مدير النظام";

            SystemAdminDashboardStats stats = await _dashboardQueryService.GetDashboardStatsAsync();

            ViewBag.TotalCompanies = stats.TotalCompanies;
            ViewBag.TotalMainNetworks = stats.TotalMainNetworks;
            ViewBag.TotalSubNetworks = stats.TotalSubNetworks;
            ViewBag.TotalClients = stats.TotalClients;
            ViewBag.ClientCountByCompany = stats.ClientCountByCompany;
            ViewBag.ClientCountByNetwork = stats.ClientCountByNetwork;
            ViewBag.ClientCountByServer = stats.ClientCountByServer;
            ViewBag.ClientCountBySector = stats.ClientCountBySector;
            ViewBag.ClientCountByReceiver = stats.ClientCountByReceiver;
            ViewBag.TotalSectors = stats.TotalSectors;
            ViewBag.SectorCountByCompany = stats.SectorCountByCompany;
            ViewBag.SectorCountByNetwork = stats.SectorCountByNetwork;
            ViewBag.SectorCountByServer = stats.SectorCountByServer;
            ViewBag.TotalReceivers = stats.TotalReceivers;
            ViewBag.ReceiverCountByCompany = stats.ReceiverCountByCompany;
            ViewBag.ReceiverCountByNetwork = stats.ReceiverCountByNetwork;
            ViewBag.ReceiverCountByServer = stats.ReceiverCountByServer;
            ViewBag.ReceiverCountBySector = stats.ReceiverCountBySector;
            ViewBag.TotalServers = stats.TotalServers;
            ViewBag.ServerCountByCompany = stats.ServerCountByCompany;
            ViewBag.CompanyOverview = stats.CompanyOverview;
            ViewBag.ActiveCompanies = stats.ActiveCompanies;
            ViewBag.FrozenCompanies = stats.FrozenCompanies;
            ViewBag.UnderConstructionCompanies = stats.UnderConstructionCompanies;
        }

        /// <summary>
        /// تحميل إحصائيات طلبات الصيانة لكل شركة ونسبة الصيانات للمشتركين
        /// </summary>
        private async Task LoadMaintenanceStats(double slaHours)
        {
            ViewData["Title"] = "طلبات الصيانة - مدير النظام";
            ViewBag.MaintenanceSlaHours = slaHours;

            List<Network> companies = await _context.Networks.Where(n => n.ParentNetworkId == null).ToListAsync();
            List<MaintenanceStatItem> maintenanceStats = [];

            foreach (Network? company in companies)
            {
                List<int> networkIds = await _context.Networks.Where(n => n.ParentNetworkId == company.Id || n.Id == company.Id).Select(n => n.Id).ToListAsync();
                int subscribersCount = await _context.Clients.CountAsync(c => c.NetworkId != null && networkIds.Contains(c.NetworkId.Value));

                IQueryable<MaintenanceRequest> requestsQuery = _context.MaintenanceRequests
                    .Include(m => m.Client)
                    .Where(m => m.Client != null && m.Client.NetworkId != null && networkIds.Contains(m.Client.NetworkId.Value));
                int totalRequests = await requestsQuery.CountAsync();
                int completedRequests = await requestsQuery.CountAsync(m => m.Status == MaintenanceRequestStatus.Completed);

                // متوسط زمن التلبية + نسبة الالتزام بالـ SLA
                List<MaintenanceCompletedTimingRow> completedTimes = await requestsQuery
                    .Where(m => m.Status == MaintenanceRequestStatus.Completed && m.CompletedDate != null)
                    .Select(m => new MaintenanceCompletedTimingRow(m.RequestDate, m.CompletedDate))
                    .ToListAsync();

                List<double> durationsHours = completedTimes
                    .Select(x => (x.CompletedDate!.Value - x.RequestDate).TotalHours)
                    .Where(h => h >= 0)
                    .ToList();

                double? avgFulfillmentHours = durationsHours.Count > 0 ? Math.Round(durationsHours.Average(), 2) : null;
                double? slaCompliancePercent = durationsHours.Count > 0
                    ? Math.Round(durationsHours.Count(h => h <= slaHours) * 100.0 / durationsHours.Count, 2)
                    : null;

                double ratio = subscribersCount > 0 ? (double)completedRequests / subscribersCount * 100.0 : 0;
                maintenanceStats.Add(new MaintenanceStatItem
                {
                    CompanyId = company.Id,
                    CompanyName = company.Name ?? "",
                    TotalRequests = totalRequests,
                    CompletedRequests = completedRequests,
                    SubscribersCount = subscribersCount,
                    RatioPercent = Math.Round(ratio, 2),
                    AvgFulfillmentHours = avgFulfillmentHours,
                    SlaCompliancePercent = slaCompliancePercent
                });
            }

            ViewBag.MaintenanceStats = maintenanceStats;
        }

        /// <summary>
        /// تحميل بيانات نقاط التحصيل (الاسم، العنوان، الجوال)
        /// </summary>
        private async Task LoadCollectionPointsData()
        {
            ViewData["Title"] = "نقاط التحصيل - مدير النظام";

            IList<ApplicationUser> collectionPointUsers = await _userManager.GetUsersInRoleAsync("CollectionPoint");
            List<CollectionPointAccount> accounts = await _context.CollectionPointAccounts
                .Include(a => a.User)
                .ToListAsync();

            List<CollectionPointDisplayItem> points = collectionPointUsers.Select(u => new CollectionPointDisplayItem
            {
                UserId = u.Id,
                Name = u.FullName ?? u.UserName ?? "",
                Address = u.Address ?? "-",
                Mobile = u.PhoneNumber ?? "-"
            }).ToList();

            ViewBag.CollectionPoints = points;
        }
    }
}
