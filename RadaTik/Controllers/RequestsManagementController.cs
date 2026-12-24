using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RadaTik.Constants;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services;
using RadaTik.Services.Clients;
using RadaTik.Services.MaintenancePricing;
using RadaTik.Services.MikroTik;
using RadaTik.ViewModels.Maintenance;

namespace RadaTik.Controllers
{

    /// <summary>
    /// إدارة طلبات الصيانة وتغيير السرعة - للمدير والموظفين
    /// </summary>
    // CompanyEmployee هو الدور الجديد للموظف التابع للشركة، و EmployeeLegacy للتوافق.
    [Authorize(Roles = RoleNames.NetworkAdministrator + "," + RoleNames.CompanyEmployee + "," + RoleNames.EmployeeLegacy)]
    [Authorize(Policy = FeaturePolicyProvider.PolicyPrefix + FeatureKeys.Requests)]
    [RequirePermission("Requests.View")]
    public partial class RequestsManagementController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IMikroTikPppoeUserService _mikroTikService;
        private readonly IPermissionService _permissionService;
        private readonly IMaintenanceBillingService _maintenanceBillingService;
        private readonly IMaintenancePricingService _maintenancePricingService;
        private readonly IMaintenanceEmployeeTaskService _maintenanceEmployeeTasks;
        private readonly ILogger<RequestsManagementController> _logger;
        private readonly ISubscriberFaultDiagnosisService _faultDiagnosis;

        private sealed record NetworkIdParentSnapshot(int Id, int? ParentNetworkId);

        public RequestsManagementController(
            ApplicationDbContext context,
            UserManager<ApplicationUser> userManager,
            IMikroTikPppoeUserService mikroTikService,
            IPermissionService permissionService,
            IMaintenanceBillingService maintenanceBillingService,
            IMaintenancePricingService maintenancePricingService,
            IMaintenanceEmployeeTaskService maintenanceEmployeeTasks,
            ILogger<RequestsManagementController> logger,
            ISubscriberFaultDiagnosisService faultDiagnosis)
        {
            _context = context;
            _userManager = userManager;
            _mikroTikService = mikroTikService;
            _permissionService = permissionService;
            _maintenanceBillingService = maintenanceBillingService;
            _maintenancePricingService = maintenancePricingService;
            _maintenanceEmployeeTasks = maintenanceEmployeeTasks;
            _logger = logger;
            _faultDiagnosis = faultDiagnosis;
        }

        /// <summary>
        /// الموافقة أو الرفض على تغيير السرعة: مدير الشبكة أو SpeedChange.Approve (أو Implement للتوافق مع الإسناد القديم).
        /// </summary>
        private Task<bool> CanApproveOrRejectSpeedChangeAsync() =>
            _permissionService.HasPermissionAsync(User, "SpeedChange.Approve");

        /// <summary>
        /// تنفيذ تغيير السرعة على المايكروتك: مدير الشبكة أو SpeedChange.Implement فقط.
        /// </summary>
        private Task<bool> CanImplementSpeedChangeAsync() =>
            _permissionService.HasPermissionAsync(User, "SpeedChange.Implement");

        private async Task<int?> ResolveCurrentNetworkIdAsync()
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            return user == null ? null : NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        }

        private static IQueryable<MaintenanceRequest> ScopeMaintenance(
            IQueryable<MaintenanceRequest> query,
            int? networkId) =>
            networkId.HasValue
                ? MaintenanceQueueRules.ForNetwork(query, networkId.Value)
                : query.Where(_ => false);

        private static IQueryable<SpeedChangeRequest> ScopeSpeedChanges(
            IQueryable<SpeedChangeRequest> query,
            int? networkId) =>
            networkId.HasValue
                ? query.Where(s => s.Client != null && s.Client.NetworkId == networkId.Value)
                : query.Where(_ => false);

        private string ResolveRequestsRouteName()
        {
            string? currentArea = RouteData.Values["area"]?.ToString();
            return string.Equals(currentArea, "CompanyEmployee", StringComparison.OrdinalIgnoreCase)
                ? "employee-requestsManagement"
                : "networkManager-requestsManagement";
        }

        private IActionResult RedirectToRequestsAction(string action, object? routeValues = null)
        {
            return RedirectToRoute(ResolveRequestsRouteName(), new Microsoft.AspNetCore.Routing.RouteValueDictionary(routeValues ?? new { }) { ["action"] = action });
        }

        #region لوحة التحكم

        /// <summary>
        /// لوحة تحكم الطلبات - عرض الطلبات المعلقة
        /// </summary>
        public async Task<IActionResult> Index()
        {
            int? networkId = await ResolveCurrentNetworkIdAsync();
            IQueryable<MaintenanceRequest> maintenance = ScopeMaintenance(_context.MaintenanceRequests, networkId);
            IQueryable<SpeedChangeRequest> speedChanges = ScopeSpeedChanges(_context.SpeedChangeRequests, networkId);

            // إحصائيات طلبات الصيانة
            ViewBag.PendingMaintenanceCount = await maintenance
                .CountAsync(m => m.Status == MaintenanceRequestStatus.Pending);
            ViewBag.InProgressMaintenanceCount = await maintenance
                .CountAsync(m => m.Status == MaintenanceRequestStatus.InProgress || m.Status == MaintenanceRequestStatus.Accepted);
            ViewBag.CompletedMaintenanceCount = await maintenance
                .CountAsync(m => m.Status == MaintenanceRequestStatus.Completed);

            // إحصائيات طلبات تغيير السرعة
            ViewBag.PendingSpeedChangeCount = await speedChanges
                .CountAsync(s => s.Status == SpeedChangeRequestStatus.Pending);
            ViewBag.ApprovedSpeedChangeCount = await speedChanges
                .CountAsync(s => s.Status == SpeedChangeRequestStatus.Approved);
            ViewBag.ImplementedSpeedChangeCount = await speedChanges
                .CountAsync(s => s.Status == SpeedChangeRequestStatus.Implemented);

            // آخر الطلبات المعلقة
            ViewBag.RecentMaintenanceRequests = await maintenance
                .Include(m => m.Client)
                .Where(m => m.Status == MaintenanceRequestStatus.Pending)
                .OrderByDescending(m => m.RequestDate)
                .Take(5)
                .ToListAsync();

            ViewBag.RecentSpeedChangeRequests = await speedChanges
                .Include(s => s.Client)
                .Include(s => s.CurrentProfile)
                .Include(s => s.RequestedProfile)
                .Where(s => s.Status == SpeedChangeRequestStatus.Pending)
                .OrderByDescending(s => s.RequestDate)
                .Take(5)
                .ToListAsync();

            return View();
        }

        /// <summary>
        /// الحصول على عدد الطلبات المعلقة (للإشعارات)
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> GetPendingRequestsCount()
        {
            int? networkId = await ResolveCurrentNetworkIdAsync();
            int maintenanceCount = await ScopeMaintenance(_context.MaintenanceRequests, networkId)
                .CountAsync(m => m.Status == MaintenanceRequestStatus.Pending ||
                                m.Status == MaintenanceRequestStatus.Accepted ||
                                m.Status == MaintenanceRequestStatus.InProgress);

            int speedChangeCount = await ScopeSpeedChanges(_context.SpeedChangeRequests, networkId)
                .CountAsync(s => s.Status == SpeedChangeRequestStatus.Pending ||
                                s.Status == SpeedChangeRequestStatus.Approved);

            return Json(new
            {
                maintenance = maintenanceCount,
                speedChange = speedChangeCount,
                total = maintenanceCount + speedChangeCount
            });
        }

        #endregion

        /// <summary>
        /// قائمة طلبات الصيانة
        /// </summary>
        public async Task<IActionResult> MaintenanceRequests(string? status = null, string? queue = null)
        {
            int? networkId = await ResolveCurrentNetworkIdAsync();
            IQueryable<MaintenanceRequest> scoped = ScopeMaintenance(_context.MaintenanceRequests, networkId);

            int pendingRequestsCount = await scoped
                .CountAsync(m => m.Status == MaintenanceRequestStatus.Pending);

            IQueryable<MaintenanceRequest> query = scoped
                .Include(m => m.Client)
                .Include(m => m.AssignedTo)
                .AsQueryable();

            // تصفية حسب الحالة
            if (!string.IsNullOrEmpty(status))
            {
                if (Enum.TryParse<MaintenanceRequestStatus>(status, out MaintenanceRequestStatus statusEnum))
                {
                    query = query.Where(m => m.Status == statusEnum);
                }
            }

            string normalizedQueue = MaintenanceQueueRules.Normalize(queue);
            query = MaintenanceQueueRules.Apply(query, normalizedQueue, AppClock.Today);

            List<MaintenanceRequest> requests = await query
                .OrderByDescending(m => m.RequestDate)
                .ToListAsync();

            ViewBag.CurrentStatus = status;
            ViewBag.CurrentQueue = normalizedQueue;
            ViewBag.PendingRequestsCount = pendingRequestsCount;
            return View(requests);
        }

        /// <summary>
        /// تفاصيل طلب صيانة
        /// </summary>
        public async Task<IActionResult> MaintenanceRequestDetails(int id)
        {
            MaintenanceRequest? request = await _context.MaintenanceRequests
                .Include(m => m.Client)
                    .ThenInclude(c => c!.Profile)
                .Include(m => m.Client)
                    .ThenInclude(c => c!.Receiver)
                        .ThenInclude(r => r!.Sector)
                .Include(m => m.AssignedTo)
                .Include(m => m.ProcessedBy)
                .FirstOrDefaultAsync(m => m.Id == id);

            if (request == null)
            {
                TempData["Error"] = AppMessages.RequestNotFound;
                return RedirectToRequestsAction(nameof(MaintenanceRequests));
            }

            // جلب قائمة الموظفين للتعيين ضمن شركة المشترك
            ViewBag.AvailableStaff = new List<ApplicationUser>();
            if (request.ClientId > 0)
            {
                int? companyNetworkId = await _maintenanceEmployeeTasks.ResolveCompanyNetworkIdForClientAsync(request.ClientId);
                if (companyNetworkId.HasValue)
                {
                    ViewBag.AvailableStaff = await _maintenanceEmployeeTasks.GetAssignableEmployeesAsync(companyNetworkId.Value);
                }
            }
            ViewBag.MaintenanceInvoice = await _context.MaintenanceInvoices
                .AsNoTracking()
                .FirstOrDefaultAsync(i => i.MaintenanceRequestId == request.Id);
            ViewBag.PricedMaintenanceOptions = await LoadPricedMaintenanceOptionsAsync(request);
            ViewBag.MaintenanceTransportFee = await LoadMaintenanceTransportFeeAsync(request);
            MaintenanceCommissionPreview commissionPreview = await LoadMaintenanceCommissionPreviewAsync(request);
            ViewBag.MaintenanceCommissionMode = commissionPreview.Mode;
            ViewBag.MaintenanceCommissionValue = commissionPreview.Value;
            ViewBag.FaultDiagnosis = await _faultDiagnosis.GetForMaintenanceRequestAsync(request.Id);

            return View(request);
        }

        /// <summary>
        /// قبول طلب صيانة
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequirePermission("MaintenanceRequests.Manage")]
        public async Task<IActionResult> AcceptMaintenanceRequest(int id, string? assignedToId)
        {
            MaintenanceRequest? request = await _context.MaintenanceRequests.FindAsync(id);
            if (request == null)
            {
                TempData["Error"] = AppMessages.RequestNotFound;
                return RedirectToAction(nameof(MaintenanceRequests));
            }

            ApplicationUser? currentUser = await _userManager.GetUserAsync(User);

            request.Status = MaintenanceRequestStatus.Accepted;
            request.AcceptedDate = DateTime.Now;
            request.ProcessedById = currentUser?.Id;

            if (!string.IsNullOrWhiteSpace(assignedToId))
            {
                int? companyNetworkId = await _maintenanceEmployeeTasks.ResolveCompanyNetworkIdForClientAsync(request.ClientId);
                if (companyNetworkId.HasValue
                    && await _maintenanceEmployeeTasks.IsAssignableEmployeeAsync(companyNetworkId.Value, assignedToId))
                {
                    request.AssignedToId = assignedToId;
                }
            }

            await _context.SaveChangesAsync();
            await _maintenanceEmployeeTasks.EnsureTaskForAssignedMaintenanceAsync(request, currentUser?.Id);

            TempData["Success"] = AppMessages.OperationSuccess;
            _logger.LogInformation($"تم قبول طلب الصيانة #{id} بواسطة {currentUser?.UserName}");

            return RedirectToRequestsAction(nameof(MaintenanceRequestDetails), new { id });
        }

        /// <summary>
        /// إسناد أو تغيير موظف مهمة الصيانة بعد تقديم الطلب.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequirePermission("MaintenanceRequests.Manage")]
        public async Task<IActionResult> AssignMaintenanceEmployee(int id, string assignedToId)
        {
            MaintenanceRequest? request = await _context.MaintenanceRequests.FindAsync(id);
            if (request == null)
            {
                TempData["Error"] = AppMessages.RequestNotFound;
                return RedirectToRequestsAction(nameof(MaintenanceRequests));
            }

            if (request.Status is MaintenanceRequestStatus.Rejected
                or MaintenanceRequestStatus.Cancelled
                or MaintenanceRequestStatus.Completed)
            {
                TempData["Error"] = "لا يمكن إسناد الطلب في هذه الحالة.";
                return RedirectToRequestsAction(nameof(MaintenanceRequestDetails), new { id });
            }

            if (string.IsNullOrWhiteSpace(assignedToId))
            {
                TempData["Error"] = "يجب اختيار موظف لإسناد المهمة.";
                return RedirectToRequestsAction(nameof(MaintenanceRequestDetails), new { id });
            }

            int? companyNetworkId = await _maintenanceEmployeeTasks.ResolveCompanyNetworkIdForClientAsync(request.ClientId);
            if (!companyNetworkId.HasValue
                || !await _maintenanceEmployeeTasks.IsAssignableEmployeeAsync(companyNetworkId.Value, assignedToId))
            {
                TempData["Error"] = "الموظف المحدد غير متاح لإسناد مهمة الصيانة.";
                return RedirectToRequestsAction(nameof(MaintenanceRequestDetails), new { id });
            }

            ApplicationUser? currentUser = await _userManager.GetUserAsync(User);
            request.AssignedToId = assignedToId;
            await _context.SaveChangesAsync();
            await _maintenanceEmployeeTasks.EnsureTaskForAssignedMaintenanceAsync(request, currentUser?.Id);

            TempData["Success"] = AppMessages.OperationSuccess;
            return RedirectToRequestsAction(nameof(MaintenanceRequestDetails), new { id });
        }

        /// <summary>
        /// بدء العمل على طلب صيانة
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequirePermission("MaintenanceRequests.Manage")]
        public async Task<IActionResult> StartMaintenanceRequest(int id)
        {
            MaintenanceRequest? request = await _context.MaintenanceRequests.FindAsync(id);
            if (request == null)
            {
                TempData["Error"] = AppMessages.RequestNotFound;
                return RedirectToRequestsAction(nameof(MaintenanceRequests));
            }

            request.Status = MaintenanceRequestStatus.InProgress;
            await _context.SaveChangesAsync();

            TempData["Success"] = AppMessages.OperationSuccess;
            return RedirectToRequestsAction(nameof(MaintenanceRequestDetails), new { id });
        }
    }
}
