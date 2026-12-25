using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using RadaTik.Constants;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Helpers;
using RadaTik.Security;
using RadaTik.Services.PricingPreview;
using RadaTik.Services;
using RadaTik.ViewModels;
using System.Linq;
using System.Threading.Tasks;
using System.Text.Json;

namespace RadaTik.Controllers
{

    // CompanyEmployee هو الدور الجديد للموظف التابع للشركة، و EmployeeLegacy للتوافق.
    [Authorize(Roles = "SystemAdministrator,NetworkAdministrator,CompanyEmployee,Employee")]
    [Authorize(Policy = FeaturePolicyProvider.PolicyPrefix + FeatureKeys.Receivers)]
    public partial class ReceiverController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IUsageBasedSubscriptionChargeService _usageChargeService;
        private readonly ICreatePricingPreviewService _pricingPreviewService;
        private readonly ILineOfSightAnalysisService _lineOfSightAnalysisService;

        public ReceiverController(
            ApplicationDbContext context,
            UserManager<ApplicationUser> userManager,
            IUsageBasedSubscriptionChargeService usageChargeService,
            ICreatePricingPreviewService pricingPreviewService,
            ILineOfSightAnalysisService lineOfSightAnalysisService)
        {
            _context = context;
            _userManager = userManager;
            _usageChargeService = usageChargeService;
            _pricingPreviewService = pricingPreviewService;
            _lineOfSightAnalysisService = lineOfSightAnalysisService;
        }

        // GET: Receiver
        [RequirePermission("Receivers.View")]
        public async Task<IActionResult> Index()
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

            if (!networkId.HasValue)
            {
                TempData["Error"] = AppMessages.SelectNetworkFirst;
                return RedirectToAction("Index", "Network");
            }

            // جلب المستقبلات للشبكة الحالية
            List<Receiver> receivers = await _context.Receivers
                .Where(r => r.NetworkId == networkId.Value)
                .Include(r => r.Sector)
                    .ThenInclude(s => s.MikroTikServer)
                .Include(r => r.Clients)
                .OrderByDescending(r => r.Id)
                .ToListAsync();
            ViewBag.PendingReceiverIds = await GetPendingReceiverIdsAsync(networkId.Value);

            // جلب المرسلات (القطاعات) مع المستقبلات الخاصة بها للشبكة الحالية من أجل الخريطة
            List<Sector> sectors = await _context.Sectors
                .Where(s => s.NetworkId == networkId.Value)
                .Include(s => s.Receivers)
                .ToListAsync();

            IEnumerable<ReceiverMapSectorSummaryJson> mapData = sectors.Select(s => new ReceiverMapSectorSummaryJson(
                s.Id,
                s.Name,
                s.Latitude,
                s.Longitude,
                s.Direction,
                s.CoverageAngle,
                s.CoverageRange,
                s.Receivers.Select(r => new ReceiverMapPointJson(r.Id, r.Name, r.Latitude, r.Longitude, r.IPAddress))));

            ViewBag.MapDataJson = JsonSerializer.Serialize(mapData);

            ViewBag.Networks = await NetworkHelper.GetAvailableNetworksAsync(_context, user, _userManager);
            ViewBag.CurrentNetworkId = networkId.Value;
            return View(receivers);
        }

        // GET: Receiver/Details/5
        [RequirePermission("Receivers.View")]
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            ApplicationUser? user = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

            if (!networkId.HasValue)
            {
                TempData["Error"] = AppMessages.SelectNetworkFirst;
                return RedirectToAction("Index", "Network");
            }

            Receiver? receiver = await _context.Receivers
                .Where(r => r.NetworkId == networkId.Value)
                .Include(r => r.Sector)
                    .ThenInclude(s => s.MikroTikServer)
                .Include(r => r.Clients)
                .FirstOrDefaultAsync(m => m.Id == id);
            if (receiver == null)
            {
                return NotFound();
            }

            HashSet<int> pendingReceiverIds = await GetPendingReceiverIdsAsync(networkId.Value);
            ViewBag.IsPendingReceiverApproval = pendingReceiverIds.Contains(receiver.Id);

            return View(receiver);
        }

        // GET: Receiver/Create
        [Authorize(Roles = "NetworkAdministrator,CompanyEmployee,Employee")]
        [RequirePermission("Receivers.Create")]
        public async Task<IActionResult> Create(string? returnUrl)
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

            if (!networkId.HasValue)
            {
                TempData["Error"] = AppMessages.SelectNetworkFirst;
                return RedirectToAction("Index", "Network");
            }

            ViewBag.WizardReturnUrl = IsSafeReturnUrl(returnUrl) ? returnUrl : null;
            await PopulateReceiverCreateViewDataAsync(user, networkId.Value, selectedSectorId: null);
            return View(new Receiver());
        }

        // POST: Receiver/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "NetworkAdministrator,CompanyEmployee,Employee")]
        [RequirePermission("Receivers.Create")]
        public async Task<IActionResult> Create(Receiver receiver, string? returnUrl)
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

            if (!networkId.HasValue)
            {
                TempData["Error"] = AppMessages.SelectNetworkFirst;
                return RedirectToAction("Index", "Network");
            }

            string? safeReturnUrl = IsSafeReturnUrl(returnUrl) ? returnUrl : null;
            ViewBag.WizardReturnUrl = safeReturnUrl;

            IList<string> userRoles = user != null
                ? await _userManager.GetRolesAsync(user)
                : Array.Empty<string>();
            bool isCompanyAdmin = userRoles.Contains(RoleNames.NetworkAdministrator);
            IReadOnlyCollection<int> companyScope = await ResolveReceiverSectorScopeAsync(networkId.Value, isCompanyAdmin);

            if (ModelState.IsValid)
            {
                // التحقق من أن القطاع يتبع نفس الشبكة
                Sector? sector = await _context.Sectors
                    .FirstOrDefaultAsync(s =>
                        s.Id == receiver.SectorId &&
                        s.NetworkId.HasValue &&
                        companyScope.Contains(s.NetworkId.Value) &&
                        s.IsActive);
                if (sector == null)
                {
                    ModelState.AddModelError("SectorId", "المرسل المحدد غير متاح (قد يكون غير معتمد بعد).");
                    await PopulateReceiverCreateViewDataAsync(user, networkId.Value, receiver.SectorId);
                    return View(receiver);
                }

                // قناع الشبكة يطابق قناع القطاع دائماً.
                if (!string.IsNullOrWhiteSpace(sector.NetworkMask))
                {
                    receiver.NetworkMask = sector.NetworkMask.Trim();
                }

                // اربط المستقبل بنفس شبكة القطاع المختار لتجنب عدم التطابق ضمن نطاق الشركة.
                receiver.NetworkId = sector.NetworkId;

                bool isEmployee = userRoles.Contains(RoleNames.CompanyEmployee) || userRoles.Contains(RoleNames.EmployeeLegacy);
                if (isEmployee && user != null)
                {
                    receiver.IsActive = false;
                    _context.Add(receiver);
                    await _context.SaveChangesAsync();

                    string requestNotes = EmployeeApprovalRequestHelper.BuildReceiverCreate(receiver.Id);
                    Network? pricingNetwork = await _context.Networks
                        .AsNoTracking()
                        .FirstOrDefaultAsync(n => n.Id == networkId.Value);
                    int pricingCompanyNetworkId = pricingNetwork?.ParentNetworkId ?? networkId.Value;
                    UsageImportChargeEstimate estimate = await _usageChargeService.EstimateImportChargeAsync(
                        pricingCompanyNetworkId,
                        PricingChargeUnit.PerReceiver,
                        1);
                    await CreateEmployeeApprovalRequestAsync(
                        networkId.Value,
                        user.Id,
                        FeatureKeys.Receivers,
                        requestNotes,
                        estimate.RequiredAmountSyp);

                    TempData["Info"] = "تم تسجيل إضافة المستقبل كطلب موافقة. سيُفعَّل بعد اعتماد مدير الشركة.";
                    return RedirectAfterReceiverCreate(safeReturnUrl, receiver.Id, nameof(Index));
                }

                _context.Add(receiver);
                await _context.SaveChangesAsync();

                Network? selectedNetwork = await _context.Networks.AsNoTracking().FirstOrDefaultAsync(n => n.Id == networkId.Value);
                int companyNetworkId = selectedNetwork?.ParentNetworkId ?? networkId.Value;
                await _usageChargeService.ChargeUsageIncreaseAsync(companyNetworkId, user!.Id, PricingChargeUnit.PerReceiver);

                TempData["Success"] = AppMessages.OperationSuccess;
                return RedirectAfterReceiverCreate(safeReturnUrl, receiver.Id, nameof(Index));
            }
            await PopulateReceiverCreateViewDataAsync(user, networkId.Value, receiver.SectorId);
            return View(receiver);
        }

        private IActionResult RedirectAfterReceiverCreate(string? returnUrl, int receiverId, string fallbackAction)
        {
            if (!string.IsNullOrWhiteSpace(returnUrl))
            {
                string separator = returnUrl.Contains('?') ? "&" : "?";
                return Redirect($"{returnUrl}{separator}receiverId={receiverId}");
            }

            return RedirectToAction(fallbackAction);
        }

        private static bool IsSafeReturnUrl(string? returnUrl) =>
            !string.IsNullOrWhiteSpace(returnUrl)
            && Uri.TryCreate(returnUrl, UriKind.Relative, out Uri? uri)
            && !returnUrl.StartsWith("//", StringComparison.Ordinal)
            && !returnUrl.Contains("://", StringComparison.Ordinal);

        /// <summary>
        /// بيانات القائمة المنسدلة + JSON الخريطة + IP التالي — مطلوبة في GET وفي POST عند إعادة عرض النموذج.
        /// </summary>
        private async Task PopulateReceiverCreateViewDataAsync(ApplicationUser? user, int networkId, int? selectedSectorId)
        {
            IList<string> userRoles = user != null
                ? await _userManager.GetRolesAsync(user)
                : Array.Empty<string>();
            bool isCompanyAdmin = userRoles.Contains(RoleNames.NetworkAdministrator);
            IReadOnlyCollection<int> sectorScope = await ResolveReceiverSectorScopeAsync(networkId, isCompanyAdmin);

            List<Sector> sectors = await _context.Sectors
                .Where(s => s.NetworkId.HasValue && sectorScope.Contains(s.NetworkId.Value) && s.IsActive)
                .OrderBy(s => s.Name)
                .ToListAsync();
            ViewData["SectorId"] = new SelectList(sectors, "Id", "Name", selectedSectorId);
            ViewBag.ReceiverCreateSectors = sectors
                .Select(s => new ReceiverCreateSectorOption(s.Id, s.Name, s.MikroTikServerId, s.NetworkMask, s.IPAddress))
                .ToList();

            HashSet<int> serverIds = sectors.Select(s => s.MikroTikServerId).ToHashSet();
            ViewBag.MikroTikServersForFilter = await _context.MikroTikServers
                .AsNoTracking()
                .Where(s => serverIds.Contains(s.Id))
                .OrderBy(s => s.Name)
                .Select(s => new ReceiverCreateServerOption(s.Id, s.Name))
                .ToListAsync();

            List<Sector> sectorsForMap = await _context.Sectors
                .AsNoTracking()
                .Where(s => s.NetworkId.HasValue && sectorScope.Contains(s.NetworkId.Value) && s.IsActive)
                .Include(s => s.Receivers)
                .ToListAsync();

            if (sectors.Count == 0)
            {
                int pendingSectorCount = await _context.NetworkServiceRequests
                    .AsNoTracking()
                    .Where(r =>
                        sectorScope.Contains(r.NetworkId) &&
                        r.Status == NetworkServiceRequestStatus.Pending &&
                        r.FeatureKey == FeatureKeys.Sectors &&
                        r.Notes != null &&
                        r.Notes.Contains("SECTOR_CREATE_PENDING:"))
                    .CountAsync();
                ViewBag.PendingSectorApprovalsCount = pendingSectorCount;
            }

            IEnumerable<ReceiverCreateMapSectorJson> mapDataForCreate = sectorsForMap.Select(s => new ReceiverCreateMapSectorJson(
                s.Id,
                s.Name,
                s.MikroTikServerId,
                s.Latitude,
                s.Longitude,
                s.Direction,
                s.CoverageAngle,
                s.CoverageRange,
                s.IPAddress,
                s.NetworkMask,
                s.ElevationMeters,
                s.AntennaHeightAglMeters,
                s.Receivers.Select(r => new ReceiverMapPointJson(r.Id, r.Name, r.Latitude, r.Longitude, r.IPAddress))));

            ViewBag.MapDataJson = JsonSerializer.Serialize(mapDataForCreate);

            ViewBag.NextIP = await ResolveNextReceiverIpAsync(networkId, selectedSectorId, sectors);
            ViewBag.DefaultMask = ResolveDefaultMask(selectedSectorId, sectors);
            ViewBag.NetworkId = networkId;
            ViewBag.Networks = await NetworkHelper.GetAvailableNetworksAsync(_context, user, _userManager);
            await LoadReceiverCreatePricingNoteAsync(networkId);
        }

        private async Task<string> ResolveNextReceiverIpAsync(int networkId, int? selectedSectorId, List<Sector> sectors)
        {
            if (selectedSectorId is > 0)
            {
                Receiver? lastOnSector = await _context.Receivers
                    .AsNoTracking()
                    .Where(r => r.SectorId == selectedSectorId.Value)
                    .OrderByDescending(r => r.CreatedDate)
                    .ThenByDescending(r => r.Id)
                    .FirstOrDefaultAsync();
                if (lastOnSector != null)
                {
                    return GenerateNextReceiverIP(lastOnSector.IPAddress);
                }

                Sector? sector = sectors.FirstOrDefault(s => s.Id == selectedSectorId.Value);
                if (sector != null && !string.IsNullOrWhiteSpace(sector.IPAddress))
                {
                    string[] parts = sector.IPAddress.Split('.');
                    if (parts.Length == 4)
                    {
                        return $"{parts[0]}.{parts[1]}.{parts[2]}.100";
                    }
                }
            }

            Receiver? lastReceiver = await _context.Receivers
                .AsNoTracking()
                .Where(r => r.NetworkId == networkId)
                .OrderByDescending(r => r.CreatedDate)
                .ThenByDescending(r => r.Id)
                .FirstOrDefaultAsync();

            return lastReceiver != null
                ? GenerateNextReceiverIP(lastReceiver.IPAddress)
                : "192.168.1.100";
        }

        private static string ResolveDefaultMask(int? selectedSectorId, List<Sector> sectors)
        {
            if (selectedSectorId is > 0)
            {
                Sector? sector = sectors.FirstOrDefault(s => s.Id == selectedSectorId.Value);
                if (sector != null && !string.IsNullOrWhiteSpace(sector.NetworkMask))
                {
                    return sector.NetworkMask.Trim();
                }
            }

            return "255.255.255.0";
        }

        private async Task<IReadOnlyCollection<int>> ResolveReceiverSectorScopeAsync(int selectedNetworkId, bool isCompanyAdmin)
        {
            if (!isCompanyAdmin)
            {
                return new[] { selectedNetworkId };
            }

            Network? selectedNetwork = await _context.Networks
                .AsNoTracking()
                .FirstOrDefaultAsync(n => n.Id == selectedNetworkId);
            int companyNetworkId = selectedNetwork?.ParentNetworkId ?? selectedNetworkId;
            return await PricingChargeHelper.GetCompanyScopeNetworkIdsAsync(_context, companyNetworkId);
        }
    }
}
