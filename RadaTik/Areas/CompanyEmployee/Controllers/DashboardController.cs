using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using global::RadaTik.Data;
using global::RadaTik.Helpers;
using global::RadaTik.Models;
using global::RadaTik.Models.Business;
using global::RadaTik.Security;
using global::RadaTik.Services;

namespace RadaTik.Areas.CompanyEmployee.Controllers;

[Area("CompanyEmployee")]
[Authorize(Roles = $"{RoleNames.CompanyEmployee},{RoleNames.EmployeeLegacy}")]
public class DashboardController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IPermissionService _permissionService;
    private readonly IFeatureAccessService _featureAccess;

    public DashboardController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        IPermissionService permissionService,
        IFeatureAccessService featureAccess)
    {
        _context = context;
        _userManager = userManager;
        _permissionService = permissionService;
        _featureAccess = featureAccess;
    }

    /// <summary>
    /// لوحة تحكم الموظف: تعرض فقط المهام المسندة إليه شخصياً.
    /// المهام غير المسندة وتركيبات التجهيز تظهر لمدير الشركة.
    /// </summary>
    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "لوحة تحكم الموظف";
        ViewData["DashboardType"] = "Employee";

        DateTime todayDate = AppClock.Today;
        DateTime tomorrowDate = todayDate.AddDays(1);
        DateTime expiringThreshold = todayDate.AddDays(3);

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

        if (!networkId.HasValue || user == null)
        {
            TempData["Error"] = "لم يتم ربط حسابك بأي شبكة. يرجى التواصل مع مدير الشركة.";
            SetEmptyDashboardViewBags();
            return View();
        }

        HashSet<string> permissionKeys = await _permissionService.GetUserPermissionKeysAsync(user.Id);
        EmployeeDepartment department = user.EmployeeDepartment;
        EmployeeDashboardFocus dashboardFocus = EmployeeDepartmentTemplates.ResolveDashboardFocus(department, permissionKeys);

        ViewBag.EmployeeDepartment = department;
        ViewBag.EmployeeDepartmentName = EmployeeDepartmentTemplates.GetDisplayName(department);
        ViewBag.DashboardFocus = dashboardFocus;

        string userId = user.Id;

        // Strict: only maintenance assigned to this employee (never unassigned / never others).
        IQueryable<MaintenanceRequest> myMaintenance = _context.MaintenanceRequests
            .Include(m => m.Client)
                .ThenInclude(c => c!.Profile)
            .Include(m => m.AssignedTo)
            .Where(m => m.Client != null
                && m.Client.NetworkId == networkId.Value
                && m.AssignedToId == userId
                && m.ScheduledVisitDate.HasValue
                && m.Status != MaintenanceRequestStatus.Completed
                && m.Status != MaintenanceRequestStatus.Rejected
                && m.Status != MaintenanceRequestStatus.Cancelled);

        List<MaintenanceRequest> maintenancePendingUntilToday = await myMaintenance
            .Where(m => m.ScheduledVisitDate!.Value.Date <= todayDate)
            .OrderBy(m => m.ScheduledVisitDate)
            .ToListAsync();

        List<MaintenanceRequest> maintenanceScheduledTomorrow = await myMaintenance
            .Where(m => m.ScheduledVisitDate!.Value.Date == tomorrowDate)
            .OrderBy(m => m.ScheduledVisitDate)
            .ToListAsync();

        // Installations have no employee assignee — owned by company manager, not the field employee.
        ViewBag.MaintenancePendingUntilToday = maintenancePendingUntilToday;
        ViewBag.InstallationPendingUntilToday = new List<Client>();
        ViewBag.MaintenanceScheduledTomorrow = maintenanceScheduledTomorrow;
        ViewBag.InstallationScheduledTomorrow = new List<Client>();
        ViewBag.ShowInstallationsOnEmployeeDashboard = false;

        ViewBag.ClientsExpiringIn3Days = await _context.Clients
            .AsNoTracking()
            .CountAsync(c => c.NetworkId == networkId.Value
                && c.AccountExpirationDate.HasValue
                && c.AccountExpirationDate.Value.Date >= todayDate
                && c.AccountExpirationDate.Value.Date <= expiringThreshold);

        ViewBag.ClientsExpired = await _context.Clients
            .AsNoTracking()
            .CountAsync(c => c.NetworkId == networkId.Value
                && c.AccountExpirationDate.HasValue
                && c.AccountExpirationDate.Value.Date < todayDate);

        ViewBag.PendingMaintenanceRequests = await _context.MaintenanceRequests
            .AsNoTracking()
            .CountAsync(m => m.Client != null
                && m.Client.NetworkId == networkId.Value
                && m.AssignedToId == userId
                && m.Status == MaintenanceRequestStatus.Pending);

        ViewBag.PendingSpeedChangeRequests = await _context.SpeedChangeRequests
            .AsNoTracking()
            .CountAsync(r => r.Client != null
                && r.Client.NetworkId == networkId.Value
                && r.Status == SpeedChangeRequestStatus.Pending);

        ViewBag.ActiveSectorsCount = await _context.Sectors
            .AsNoTracking()
            .CountAsync(s => s.NetworkId == networkId.Value && s.IsActive);

        ViewBag.ActiveReceiversCount = await _context.Receivers
            .AsNoTracking()
            .CountAsync(r => r.NetworkId == networkId.Value && r.IsActive);

        ViewBag.TotalClientsCount = await _context.Clients
            .AsNoTracking()
            .CountAsync(c => c.NetworkId == networkId.Value);

        await PopulateErpTaskSummaryAsync(user);

        return View();
    }

    /// <summary>محفظة الموظف — راتب ومستحقات (وليس محفظة الشركة).</summary>
    public IActionResult Wallet()
    {
        return RedirectToAction("Index", "MyPayroll", new { area = "CompanyEmployee" });
    }

    private async Task PopulateErpTaskSummaryAsync(ApplicationUser user)
    {
        ViewBag.ShowErpTasks = false;
        ViewBag.ErpOpenTaskCount = 0;
        ViewBag.ErpOverdueTaskCount = 0;

        if (!await _featureAccess.HasFeatureAsync(User, HttpContext, FeatureKeys.Erp))
        {
            return;
        }

        CompanyBusinessScopeHelper.CompanyScope? scope = await CompanyBusinessScopeHelper.ResolveAsync(
            HttpContext, _context, _userManager, User);
        if (scope == null)
        {
            return;
        }

        DateTime today = AppClock.Today;
        IQueryable<CompanyEmployeeTask> openQuery = _context.CompanyEmployeeTasks.AsNoTracking()
            .Where(t =>
                t.CompanyNetworkId == scope.CompanyNetworkId
                && t.AssignedToUserId == user.Id
                && (t.Status == CompanyEmployeeTaskStatus.Pending
                    || t.Status == CompanyEmployeeTaskStatus.InProgress));

        ViewBag.ShowErpTasks = true;
        ViewBag.ErpOpenTaskCount = await openQuery.CountAsync();
        ViewBag.ErpOverdueTaskCount = await openQuery.CountAsync(t =>
            t.DueDate != null && t.DueDate.Value.Date < today);
    }

    private void SetEmptyDashboardViewBags()
    {
        ViewBag.MaintenancePendingUntilToday = new List<MaintenanceRequest>();
        ViewBag.InstallationPendingUntilToday = new List<Client>();
        ViewBag.MaintenanceScheduledTomorrow = new List<MaintenanceRequest>();
        ViewBag.InstallationScheduledTomorrow = new List<Client>();
        ViewBag.ShowInstallationsOnEmployeeDashboard = false;
        ViewBag.EmployeeDepartment = EmployeeDepartment.None;
        ViewBag.EmployeeDepartmentName = EmployeeDepartmentTemplates.GetDisplayName(EmployeeDepartment.None);
        ViewBag.DashboardFocus = EmployeeDashboardFocus.Balanced;
        ViewBag.ClientsExpiringIn3Days = 0;
        ViewBag.ClientsExpired = 0;
        ViewBag.PendingMaintenanceRequests = 0;
        ViewBag.PendingSpeedChangeRequests = 0;
        ViewBag.ActiveSectorsCount = 0;
        ViewBag.ActiveReceiversCount = 0;
        ViewBag.TotalClientsCount = 0;
        ViewBag.ShowErpTasks = false;
        ViewBag.ErpOpenTaskCount = 0;
        ViewBag.ErpOverdueTaskCount = 0;
    }
}
