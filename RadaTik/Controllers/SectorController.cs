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
using RadaTik.Services.MikroTik;
using RadaTik.Services.PricingPolicies;
using RadaTik.Services.SectorRadio;
using RadaTik.ViewModels.Sector;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace RadaTik.Controllers
{

    // CompanyEmployee هو الدور الجديد للموظف التابع للشركة، و EmployeeLegacy للتوافق.
    [Authorize(Roles = "NetworkAdministrator,CompanyEmployee,Employee")]
    [Authorize(Policy = FeaturePolicyProvider.PolicyPrefix + FeatureKeys.Sectors)]
    public partial class SectorController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IUsageBasedSubscriptionChargeService _usageChargeService;
        private readonly ICreatePricingPreviewService _pricingPreviewService;
        private readonly ISenderPricingOrchestrator _senderPricingOrchestrator;
        private readonly IMikroTikSectorService _mikroTikSectorService;
        private readonly ISectorRadioMetricsQueue _sectorRadioQueue;
        private readonly ILineOfSightAnalysisService _lineOfSight;

        public SectorController(
            ApplicationDbContext context,
            UserManager<ApplicationUser> userManager,
            IUsageBasedSubscriptionChargeService usageChargeService,
            ICreatePricingPreviewService pricingPreviewService,
            ISenderPricingOrchestrator senderPricingOrchestrator,
            IMikroTikSectorService mikroTikSectorService,
            ISectorRadioMetricsQueue sectorRadioQueue,
            ILineOfSightAnalysisService lineOfSight)
        {
            _context = context;
            _userManager = userManager;
            _usageChargeService = usageChargeService;
            _pricingPreviewService = pricingPreviewService;
            _senderPricingOrchestrator = senderPricingOrchestrator;
            _mikroTikSectorService = mikroTikSectorService;
            _sectorRadioQueue = sectorRadioQueue;
            _lineOfSight = lineOfSight;
        }

        // GET: Sector
        [RequirePermission("Sectors.View")]
        public virtual async Task<IActionResult> Index()
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

            if (!networkId.HasValue)
            {
                TempData["Error"] = AppMessages.SelectNetworkFirst;
                return RedirectToAction("Index", "Network");
            }

            List<Sector> sectors = await _context.Sectors
                .AsNoTracking()
                .Where(s => s.NetworkId == networkId.Value)
                .Include(s => s.MikroTikServer)
                .OrderBy(s => s.Name)
                .ToListAsync();

            Dictionary<int, int> receiverCounts = await _context.Receivers
                .AsNoTracking()
                .Where(r => r.Sector!.NetworkId == networkId.Value)
                .GroupBy(r => r.SectorId)
                .Select(g => new { SectorId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.SectorId, x => x.Count);

            Dictionary<int, int> userCountsBySector = await _context.Clients
                .AsNoTracking()
                .Where(c => c.Receiver != null && c.Receiver.Sector.NetworkId == networkId.Value)
                .GroupBy(c => c.Receiver!.SectorId)
                .Select(g => new { SectorId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.SectorId, x => x.Count);

            ViewBag.SectorReceiverCounts = receiverCounts;
            ViewBag.SectorUserCounts = userCountsBySector;
            ViewBag.TotalReceivers = receiverCounts.Values.Sum();
            ViewBag.TotalUsers = userCountsBySector.Values.Sum();

            List<MikroTikServer> importServers = await _context.MikroTikServers
                .AsNoTracking()
                .Where(s => s.NetworkId == networkId.Value && s.IsActive)
                .OrderBy(s => s.Name)
                .ToListAsync();
            ViewBag.SectorImportServers = importServers;

            Network? selectedNetwork = await _context.Networks
                .AsNoTracking()
                .FirstOrDefaultAsync(n => n.Id == networkId.Value);
            int companyNetworkId = selectedNetwork?.ParentNetworkId ?? networkId.Value;

            // معاينة الاستيراد تُحمَّل عبر AJAX بعد عرض الصفحة — تجنباً لانتظار اتصال كل سيرفر MikroTik عند كل فتح للتبويب.
            ViewBag.ImportPreviewByServer = new Dictionary<int, ImportSectorsPreviewResult>();
            ViewBag.ImportChargeByServer = new Dictionary<int, UsageImportChargeEstimate>();

            UsageImportChargeEstimate baseUnitEstimate = await _usageChargeService.EstimateImportChargeAsync(
                companyNetworkId,
                PricingChargeUnit.PerSector,
                1);
            ViewBag.SectorImportUnitPrice = baseUnitEstimate.UnitPriceSyp;

            ViewBag.Networks = await NetworkHelper.GetAvailableNetworksAsync(_context, user, _userManager);
            ViewBag.CurrentNetworkId = networkId.Value;
            return View(sectors);
        }

        /// <summary>
        /// معاينة استيراد القطاعات من MikroTik (تُستدعى بعد تحميل الصفحة) لتفادي حظر الاستجابة باتصالات API المتعددة.
        /// </summary>
        [HttpGet]
        [RequirePermission("Sectors.View")]
        public async Task<IActionResult> GetImportPreviewsData(CancellationToken cancellationToken = default)
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

            if (!networkId.HasValue)
            {
                return Json(new { ok = false, error = "no_network" });
            }

            List<MikroTikServer> importServers = await _context.MikroTikServers
                .AsNoTracking()
                .Where(s => s.NetworkId == networkId.Value && s.IsActive)
                .OrderBy(s => s.Name)
                .ToListAsync(cancellationToken);

            Network? selectedNetwork = await _context.Networks
                .AsNoTracking()
                .FirstOrDefaultAsync(n => n.Id == networkId.Value, cancellationToken);
            int companyNetworkId = selectedNetwork?.ParentNetworkId ?? networkId.Value;

            UsageImportChargeEstimate baseUnitEstimate = await _usageChargeService.EstimateImportChargeAsync(
                companyNetworkId,
                PricingChargeUnit.PerSector,
                1);

            if (importServers.Count == 0)
            {
                return Json(new
                {
                    ok = true,
                    unitPrice = baseUnitEstimate.UnitPriceSyp,
                    servers = Array.Empty<object>()
                });
            }

            // يجب تنفيذ المعاينات بشكل متسلسل: DbContext غير آمن للاستخدام المتوازي، وTask.WhenAll كان يشغّل عدة استعلامات دفعة واحدة.
            List<(MikroTikServer server, ImportSectorsPreviewResult preview, UsageImportChargeEstimate estimate)> completed = new List<(RadaTik.Models.MikroTikServer server, RadaTik.Services.ImportSectorsPreviewResult preview, RadaTik.Services.UsageImportChargeEstimate estimate)>();
            foreach (MikroTikServer? server in importServers)
            {
                ImportSectorsPreviewResult preview = await _mikroTikSectorService.BuildSectorsImportPreviewAsync(server.Id, networkId.Value);
                UsageImportChargeEstimate estimate = await _usageChargeService.EstimateImportChargeAsync(
                    companyNetworkId,
                    PricingChargeUnit.PerSector,
                    preview.ImportableSectorsCount);
                completed.Add((server, preview, estimate));
            }

            List<SectorImportPreviewServerJson> servers = completed.Select(x => new SectorImportPreviewServerJson(
                x.server.Id,
                x.server.Name,
                x.server.Host,
                x.preview.TotalInterfacesOnServer,
                x.preview.ImportableSectorsCount,
                x.preview.ExistingSectorsCount,
                x.preview.MissingIpCount,
                x.preview.IsRadioInterfaceCommandUnsupported,
                x.preview.PreviewNote,
                x.estimate.UnitPriceSyp,
                x.estimate.RequiredAmountSyp,
                x.estimate.WalletBalance)).ToList();

            return Json(new
            {
                ok = true,
                unitPrice = baseUnitEstimate.UnitPriceSyp,
                servers
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequirePermission("Sectors.Create")]
        public async Task<IActionResult> ImportFromMikroTik(int mikroTikServerId)
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

            if (!networkId.HasValue)
            {
                TempData["Error"] = AppMessages.SelectNetworkFirst;
                return RedirectToAction(nameof(Index));
            }

            Network? selectedNetwork = await _context.Networks
                .AsNoTracking()
                .FirstOrDefaultAsync(n => n.Id == networkId.Value);
            int companyNetworkId = selectedNetwork?.ParentNetworkId ?? networkId.Value;
            ImportSectorsPreviewResult preview = await _mikroTikSectorService.BuildSectorsImportPreviewAsync(mikroTikServerId, networkId.Value);
            if (preview.ImportableSectorsCount <= 0)
            {
                TempData["Error"] = "لا توجد قطاعات جديدة قابلة للاستيراد من هذا السيرفر حالياً.";
                return RedirectToAction(nameof(Index));
            }

            UsageImportChargeEstimate estimate = await _usageChargeService.EstimateImportChargeAsync(
                companyNetworkId,
                PricingChargeUnit.PerSector,
                preview.ImportableSectorsCount);
            if (estimate.HasCharge && !estimate.HasSufficientBalance)
            {
                TempData["Error"] = $"❌ لا يمكن تنفيذ الاستيراد: الرصيد الحالي ({estimate.WalletBalance:N2}) أقل من المبلغ المطلوب ({estimate.RequiredAmountSyp:N2}) ل.س.ج.";
                return RedirectToAction(nameof(Index));
            }

            ImportSectorsResult result = await _mikroTikSectorService.ImportSectorsFromMikroTikAsync(mikroTikServerId, networkId.Value);
            if (result.Success)
            {
                if (result.AddedCount > 0 && user != null)
                {
                    await _usageChargeService.ChargeUsageIncreaseAsync(companyNetworkId, user.Id, PricingChargeUnit.PerSector);
                }
                TempData["Success"] = result.Message;
                if (result.Errors.Any())
                {
                    TempData["ImportSectorWarnings"] = string.Join(" | ", result.Errors.Take(8));
                }
            }
            else
            {
                TempData["Error"] = result.Message;
            }

            return RedirectToAction(nameof(Index));
        }

        // GET: Sector/Details/5
        [RequirePermission("Sectors.View")]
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

            Sector? sector = await _context.Sectors
                .Where(s => s.NetworkId == networkId.Value)
                .Include(s => s.MikroTikServer)
                .Include(s => s.Receivers)
                .ThenInclude(r => r.Clients)
                .FirstOrDefaultAsync(m => m.Id == id);
            if (sector == null)
            {
                return NotFound();
            }

            return View(sector);
        }

        // GET: Sector/Create
        [RequirePermission("Sectors.Create")]
        public async Task<IActionResult> Create()
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

            if (!networkId.HasValue)
            {
                TempData["Error"] = AppMessages.SelectNetworkFirst;
                return RedirectToAction("Index", "Network");
            }

            // جلب قائمة خوادم MikroTik للشبكة المحددة
            List<MikroTikServer> servers = await _context.MikroTikServers
                .Where(s => s.NetworkId == networkId.Value)
                .ToListAsync();
            ViewBag.MikroTikServers = new SelectList(servers, "Id", "Name");

            // توليد IP تلقائي
            Sector? lastSector = await _context.Sectors
                .Where(s => s.NetworkId == networkId.Value)
                .OrderByDescending(s => s.Id)
                .FirstOrDefaultAsync();

            string nextIp;
            if (lastSector != null)
            {
                nextIp = GenerateNextIP(lastSector.IPAddress ?? "10.1.1.10");
            }
            else
            {
                nextIp = "10.1.1.10";
            }

            ViewBag.NextIP = nextIp;
            ViewBag.NetworkId = networkId.Value;
            ViewBag.Networks = await NetworkHelper.GetAvailableNetworksAsync(_context, user, _userManager);
            await LoadSectorCreatePricingNoteAsync(networkId.Value);
            return View(new Sector
            {
                IPAddress = nextIp,
                NetworkMask = "255.255.255.0"
            });
        }
    }
}
