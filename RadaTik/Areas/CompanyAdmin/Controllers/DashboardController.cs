using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using global::RadaTik.Constants;
using global::RadaTik.Data;
using global::RadaTik.Helpers;
using global::RadaTik.Models;
using global::RadaTik.Security;
using global::RadaTik.Services;
using global::RadaTik.Services.Clients;
using global::RadaTik.Services.Dashboard;
using RadaTik.Domain.Common;
using RadaTik.Domain.Dashboard;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

[Area("CompanyAdmin")]
[Authorize(Roles = RoleNames.NetworkOrSystemAdministrator)]
public partial class DashboardController(
    ApplicationDbContext context,
    UserManager<ApplicationUser> userManager,
    IFeatureAccessService featureAccess,
    ICompanyBusinessSummaryService businessSummaryService,
    ICompanyLaunchWizardService launchWizardService,
    ICompanyAdminDashboardQueryService dashboardQuery,
    IDashboardLiveConnectionInsightsService liveConnectionInsights,
    IClientLiveConnectionRefreshService liveConnectionRefresh) : Controller
{
    private sealed record InsightsReceiverRawRow(
        int Id,
        string Name,
        double Latitude,
        double Longitude,
        int Clients,
        string SectorName,
        string? IpAddress,
        bool IsActive);

    private sealed record InsightsReceiverOutRow(
        int Id,
        string Name,
        double Latitude,
        double Longitude,
        int Clients,
        string SectorName,
        string? IpAddress,
        bool IsActive,
        string DetailsUrl);

    private sealed record InsightsSectorRawRow(
        int Id,
        string Name,
        double Lat,
        double Lng,
        double Direction,
        double CoverageAngle,
        double CoverageRange,
        int ReceiverCount,
        int SubscriberCount,
        decimal PackagesTotal,
        string? IpAddress,
        bool IsActive);

    private sealed record InsightsSectorOutRow(
        int Id,
        string Name,
        double Lat,
        double Lng,
        double Direction,
        double CoverageAngle,
        double CoverageRange,
        int ReceiverCount,
        int SubscriberCount,
        decimal PackagesTotal,
        string? IpAddress,
        bool IsActive,
        string DetailsUrl);

    private sealed record InsightsActivityRow(int Id, string Title, DateTime At);

    private readonly ApplicationDbContext _context = context;
    private readonly UserManager<ApplicationUser> _userManager = userManager;
    private readonly IFeatureAccessService _featureAccess = featureAccess;
    private readonly ICompanyBusinessSummaryService _businessSummaryService = businessSummaryService;
    private readonly ICompanyLaunchWizardService _launchWizardService = launchWizardService;
    private readonly ICompanyAdminDashboardQueryService _dashboardQuery = dashboardQuery;
    private readonly IDashboardLiveConnectionInsightsService _liveConnectionInsights = liveConnectionInsights;
    private readonly IClientLiveConnectionRefreshService _liveConnectionRefresh = liveConnectionRefresh;

    /// <summary>
    /// لوحة تحكم مدير الشركة (NetworkAdministrator) - إحصائيات الشبكة الحالية.
    /// </summary>
    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "لوحة تحكم مدير الشركة";
        ViewData["DashboardType"] = "Admin";
        // Helps CSS match React /app/manager sidebar (hide unrelated sections on desktop).
        // Scoped page hooks (sidebar via CompanySidebarNavBuilder / App catalogs).
        ViewData["BodyClass"] = "manager-dashboard-page";

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null || !user.NetworkId.HasValue)
        {
            TempData["Info"] = "يرجى إنشاء شبكة أولاً قبل البدء في استخدام النظام";
            return RedirectToAction("Create", "Network", new { area = "CompanyAdmin" });
        }

        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        ServiceResult networkOk = NetworkDashboardMetricsRules.EnsureNetworkSelected(networkId);
        if (!networkOk.IsSuccess)
        {
            TempData["Error"] = networkOk.ErrorMessage ?? AppMessages.SelectNetworkFirst;
            return RedirectToAction("Index", "Network", new { area = "CompanyAdmin" });
        }

        CompanyAdminDashboardSnapshot snapshot = await _dashboardQuery.GetIndexSnapshotAsync(networkId!.Value);

        ViewBag.TotalClients = snapshot.TotalClients;
        ViewBag.ActiveClients = snapshot.ActiveClients;
        ViewBag.InactiveClients = snapshot.InactiveClients;
        ViewBag.TotalSectors = snapshot.TotalSectors;
        ViewBag.ActiveSectors = snapshot.ActiveSectors;
        ViewBag.TotalReceivers = snapshot.TotalReceivers;
        ViewBag.ActiveReceivers = snapshot.ActiveReceivers;
        ViewBag.TotalServers = snapshot.TotalServers;
        ViewBag.ActiveServers = snapshot.ActiveServers;
        ViewBag.ExpiredSubscriptions = snapshot.ExpiredSubscriptions;
        ViewBag.ExpiringInWeek = snapshot.ExpiringInWeek;
        ViewBag.RecentClients = snapshot.RecentClients;
        ViewBag.PlanUsage = snapshot.PlanUsage;
        ViewBag.NewClientsThisMonth = snapshot.NewClientsThisMonth;
        ViewBag.ClientsChangePercent = snapshot.ClientsChangePercent;
        ViewBag.OverdueMaintenanceCount = snapshot.OverdueMaintenanceCount;
        ViewBag.UnassignedMaintenanceCount = snapshot.UnassignedMaintenanceCount;
        ViewBag.OverdueInstallationCount = snapshot.OverdueInstallationCount;

        CompanyAdminOperationsSnapshot operations = await _dashboardQuery.GetOperationsSnapshotAsync(networkId.Value);
        ViewBag.PendingRequests = operations.PendingRequests;
        ViewBag.PendingEmployeeApprovals = operations.PendingEmployeeApprovals;
        ViewBag.PendingRenewalRequests = operations.PendingRenewalRequests;
        ViewBag.PendingClientTopUps = operations.PendingClientTopUps;

        ViewBag.Networks = await NetworkHelper.GetAvailableNetworksAsync(_context, user, _userManager);
        ViewBag.CurrentNetworkId = networkId;

        Network? selectedNetwork = await _context.Networks.AsNoTracking()
            .FirstOrDefaultAsync(n => n.Id == networkId.Value);
        if (selectedNetwork != null)
        {
            int companyNetworkId = selectedNetwork.ParentNetworkId ?? selectedNetwork.Id;
            bool hasBusinessModule = await _featureAccess.HasFeatureAsync(User, HttpContext, FeatureKeys.Warehouse)
                || await _featureAccess.HasFeatureAsync(User, HttpContext, FeatureKeys.MoneyDiary)
                || await _featureAccess.HasFeatureAsync(User, HttpContext, FeatureKeys.Payroll);
            bool hasRequests = await _featureAccess.HasFeatureAsync(User, HttpContext, FeatureKeys.Requests);
            ViewBag.ShowCompanyBusiness = hasBusinessModule;
            ViewBag.ShowMaintenanceInvoicesSummary = hasRequests;
            if (hasBusinessModule || hasRequests)
            {
                ViewBag.CompanyBusinessSummary = await _businessSummaryService.GetSummaryAsync(companyNetworkId);
            }
        }

        ViewBag.LaunchWizard = await _launchWizardService.GetAsync(user.Id, networkId.Value);

        // مسار صريح يتجنب فشل حل موقع العرض إذا تعثر محرك المناطق أو التجميع.
        return View("~/Areas/CompanyAdmin/Views/Dashboard/Index.cshtml");
    }
}
