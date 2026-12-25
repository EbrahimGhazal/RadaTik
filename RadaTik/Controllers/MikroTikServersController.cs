using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using RadaTik.Constants;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services;
using RadaTik.Services.Clients;
using RadaTik.Services.MikroTik;
using RadaTik.Services.PricingPreview;
using RadaTik.Services.SystemAdminPricing;
using RadaTik.Services.Traffic;
using RadaTik.Helpers;
using RadaTik.Security;
using RadaTik.ViewModels.MikroTikServers;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore.Storage;

namespace RadaTik.Controllers
{
    [Authorize(Roles = "NetworkAdministrator,CompanyEmployee,EmployeeLegacy")]
    [RequirePermission("MikroTikServers.View")]
    public partial class MikroTikServersController : Controller
    {
        private const string MikroTikServersFeatureKey = FeatureKeys.MikroTikServers;
        private readonly ApplicationDbContext _context;
        private readonly IMikroTikPppoeUserService _mikroTikPppoe;
        private readonly IMikroTikUserImportService _mikroTikImport;
        private readonly IClientImportOrchestrator _clientImport;
        private readonly IMikroTikProfilesService _mikroTikProfilesService;
        private readonly ILogger<MikroTikServersController> _logger;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IUsageBasedSubscriptionChargeService _usageChargeService;
        private readonly ICreatePricingPreviewService _pricingPreviewService;
        private readonly ITrafficAlertSettingsService _trafficAlertSettings;
        private readonly IMikroTikServerBackupService _serverBackup;
        private readonly MikroTikConnectionSupport _connections;

        public MikroTikServersController(
            ApplicationDbContext context,
            IMikroTikPppoeUserService mikroTikPppoe,
            IMikroTikUserImportService mikroTikImport,
            IClientImportOrchestrator clientImport,
            IMikroTikProfilesService mikroTikProfilesService,
            ILogger<MikroTikServersController> logger,
            UserManager<ApplicationUser> userManager,
            IUsageBasedSubscriptionChargeService usageChargeService,
            ICreatePricingPreviewService pricingPreviewService,
            ITrafficAlertSettingsService trafficAlertSettings,
            IMikroTikServerBackupService serverBackup,
            MikroTikConnectionSupport connections)
        {
            _context = context;
            _mikroTikPppoe = mikroTikPppoe;
            _mikroTikImport = mikroTikImport;
            _clientImport = clientImport;
            _mikroTikProfilesService = mikroTikProfilesService;
            _logger = logger;
            _userManager = userManager;
            _usageChargeService = usageChargeService;
            _pricingPreviewService = pricingPreviewService;
            _trafficAlertSettings = trafficAlertSettings;
            _serverBackup = serverBackup;
            _connections = connections;
        }

        private static void NormalizeApiSslEndpoint(MikroTikServer server)
        {
            if (server.Port == 8729)
            {
                server.UseApiSsl = true;
            }

            if (server.UseApiSsl && server.Port == 8728)
            {
                server.Port = 8729;
            }
        }

        private bool TryVerifyApiSslConnection(MikroTikServer server, out string error)
        {
            error = string.Empty;
            if (!server.UseApiSsl && server.Port != 8729)
            {
                return true;
            }

            try
            {
                using IDisposable connection = _connections.CreateConnectionWithRetry(
                    server,
                    maxRetries: 1,
                    verifyWithResourcePrint: true);
                return true;
            }
            catch (Exception ex)
            {
                error = "تعذر فتح API-SSL على الراوتر. فعّل خدمة api-ssl والمنفذ 8729، وتأكد أن كلمات مرور المشتركين لن تُمس. " + ex.Message;
                return false;
            }
        }

        // GET: MikroTikServers
        public async Task<IActionResult> Index(int? selectedNetworkId)
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
            List<Network> networks = await NetworkHelper.GetAvailableNetworksAsync(_context, user, _userManager);

            if (!networkId.HasValue)
            {
                TempData["Error"] = AppMessages.SelectNetworkFirst;
                return RedirectToAction("Index", "Network");
            }

            HashSet<int> accessibleNetworkIds = networks.Select(n => n.Id).ToHashSet();
            bool showAllNetworks = selectedNetworkId.HasValue && selectedNetworkId.Value == 0;
            int effectiveNetworkId = selectedNetworkId.HasValue && selectedNetworkId.Value > 0
                ? selectedNetworkId.Value
                : networkId.Value;

            if (!showAllNetworks && !accessibleNetworkIds.Contains(effectiveNetworkId))
            {
                TempData["Error"] = "الشبكة المحددة غير متاحة لك.";
                return RedirectToAction(nameof(Index));
            }

            IQueryable<MikroTikServer> serversQuery = _context.MikroTikServers
                .Include(s => s.Network)
                .AsQueryable();

            if (showAllNetworks)
            {
                serversQuery = serversQuery.Where(s => s.NetworkId.HasValue && accessibleNetworkIds.Contains(s.NetworkId.Value));
            }
            else
            {
                serversQuery = serversQuery.Where(s => s.NetworkId == effectiveNetworkId);
            }

            List<MikroTikServer> servers = await serversQuery.ToListAsync();

            ViewBag.Networks = networks;
            ViewBag.CurrentNetworkId = networkId;
            ViewBag.SelectedNetworkId = showAllNetworks ? 0 : effectiveNetworkId;
            ViewBag.ShowAllNetworks = showAllNetworks;
            ViewBag.IsAllNetworksSelection = showAllNetworks;
            if (!showAllNetworks)
            {
                await PopulateServerRenewalSummaryAsync(effectiveNetworkId);
            }
            else
            {
                int activeServersCount = servers.Count(s => s.IsActive);
                ViewBag.ServerRenewalHasPricing = false;
                ViewBag.ServerRenewalPeriodLabel = "غير متاح عند اختيار كل الشبكات";
                ViewBag.ServerRenewalActiveServers = activeServersCount;
                ViewBag.ServerRenewalAdditionalServers = Math.Max(0, activeServersCount - 1);
                ViewBag.ServerRenewalUnitPriceSyp = 0m;
                ViewBag.ServerRenewalEstimatedAmountSyp = 0m;
            }

            return View(servers);
        }

        // GET: MikroTikServers/Details/5
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            ApplicationUser? user = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
            if (user == null || !networkId.HasValue)
            {
                TempData["Error"] = AppMessages.SelectNetworkFirst;
                return RedirectToAction("Index", "Network");
            }

            MikroTikServer? mikrotikServer = await _context.MikroTikServers
                .FirstOrDefaultAsync(m => m.Id == id && m.NetworkId == networkId.Value);
            if (mikrotikServer == null)
            {
                return NotFound();
            }

            await PopulateServerRenewalSummaryAsync(networkId.Value);
            return View(mikrotikServer);
        }

        // GET: MikroTikServers/Create
        [RequirePermission("MikroTikServers.Create")]
        public async Task<IActionResult> Create()
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

            if (!networkId.HasValue)
            {
                TempData["Error"] = AppMessages.SelectNetworkFirst;
                return RedirectToAction("Index", "Network");
            }

            // جلب قائمة الشبكات المتاحة للمستخدم
            List<Network> networks = await NetworkHelper.GetAvailableNetworksAsync(_context, user, _userManager);
            bool requiresExplicitNetworkSelection = networks.Count > 1;
            ViewBag.Networks = new SelectList(networks, "Id", "Name", requiresExplicitNetworkSelection ? null : networkId);
            ViewBag.CurrentNetworkId = networkId;
            ViewBag.RequiresExplicitNetworkSelection = requiresExplicitNetworkSelection;
            await PopulateServerPricingPreviewAsync(user!, networkId.Value);

            return View();
        }

        // POST: MikroTikServers/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequirePermission("MikroTikServers.Create")]
        public async Task<IActionResult> Create([Bind("Name,Host,Port,UseApiSsl,User,Pass,Notes,UserID,IsActive,NetworkId")] MikroTikServer mikrotikServer)
        {
            try
            {
                ApplicationUser? user = await _userManager.GetUserAsync(User);
                int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

                if (!networkId.HasValue)
                {
                    TempData["Error"] = AppMessages.SelectNetworkFirst;
                    return RedirectToAction("Index", "Network");
                }

                if (!mikrotikServer.NetworkId.HasValue)
                {
                    ModelState.AddModelError("NetworkId", "يرجى تحديد الشبكة التي سيتم إضافة السيرفر لها.");
                }

                int selectedNetworkId = mikrotikServer.NetworkId ?? 0;
                if (mikrotikServer.NetworkId.HasValue)
                {
                    bool hasAccess = await NetworkHelper.IsNetworkAccessibleAsync(HttpContext, _context, user, selectedNetworkId);
                    if (!hasAccess)
                    {
                        ModelState.AddModelError("NetworkId", "الشبكة المحددة غير متاحة لك.");
                    }
                }

                (FeaturePricing? initialServerPricing, FeaturePricing? renewalServerPricing) = await GetServerPricingSettingsAsync();
                RecurringPricingPolicy recurringPolicy = RecurringPricingPolicyCodec.ReadFromPricings(initialServerPricing, renewalServerPricing);
                Network? selectedNetwork = await _context.Networks
                    .AsNoTracking()
                    .FirstOrDefaultAsync(n => n.Id == selectedNetworkId);
                int companyNetworkId = selectedNetwork?.ParentNetworkId ?? selectedNetworkId;
                List<int> scopeNetworkIds = await _context.Networks
                    .AsNoTracking()
                    .Where(n => n.Id == companyNetworkId || n.ParentNetworkId == companyNetworkId)
                    .Select(n => n.Id)
                    .ToListAsync();

                int currentServersCount = await _context.MikroTikServers
                    .AsNoTracking()
                    .CountAsync(s => s.IsActive && s.NetworkId.HasValue && scopeNetworkIds.Contains(s.NetworkId.Value));
                bool shouldChargeNow = currentServersCount >= recurringPolicy.FreeInitialUnits;
                decimal oneTimeChargeAmount = initialServerPricing != null
                    ? WalletMath.CeilSyp(initialServerPricing.AmountSYP)
                    : 0m;

                if (shouldChargeNow)
                {
                    if (initialServerPricing == null || initialServerPricing.BillingPeriod != PricingBillingPeriod.OneTime)
                    {
                        ModelState.AddModelError(string.Empty,
                            AppMessages.PricingNotConfigured);
                    }

                    if (renewalServerPricing == null || renewalServerPricing.BillingPeriod == PricingBillingPeriod.OneTime)
                    {
                        ModelState.AddModelError(string.Empty,
                            AppMessages.PricingNotConfigured);
                    }
                }

                if (ModelState.IsValid)
                {
                    await using IDbContextTransaction tx = await _context.Database.BeginTransactionAsync();

                    // تعيين التواريخ
                    mikrotikServer.CreatedAt = DateTime.Now;
                    mikrotikServer.UpdatedAt = DateTime.Now;

                    // إذا لم يتم تحديد اسم، استخدم المضيف كاسم
                    if (string.IsNullOrWhiteSpace(mikrotikServer.Name))
                    {
                        mikrotikServer.Name = mikrotikServer.Host;
                    }

                    // تعيين الشبكة
                    mikrotikServer.NetworkId = selectedNetworkId;

                    // منع التكرار فقط عند تطابق الشبكة + المضيف + المنفذ معًا
                    string hostKey = (mikrotikServer.Host ?? string.Empty).Trim();
                    mikrotikServer.Host = hostKey;
                    NormalizeApiSslEndpoint(mikrotikServer);
                    MikroTikServer? existingServer = await _context.MikroTikServers
                        .AsNoTracking()
                        .FirstOrDefaultAsync(s =>
                            s.NetworkId == selectedNetworkId
                            && s.Port == mikrotikServer.Port
                            && s.Host.ToLower() == hostKey.ToLower());

                    if (existingServer != null)
                    {
                        ModelState.AddModelError(string.Empty,
                            "يوجد بالفعل خادم بنفس اسم المضيف ونفس المنفذ في هذه الشبكة. غيّر المضيف أو المنفذ أو الشبكة.");
                        await tx.RollbackAsync();
                        await RebuildCreateViewStateAsync(user!, selectedNetworkId);
                        return View(mikrotikServer);
                    }

                    if (!TryVerifyApiSslConnection(mikrotikServer, out string sslError))
                    {
                        ModelState.AddModelError(string.Empty, sslError);
                        await tx.RollbackAsync();
                        await RebuildCreateViewStateAsync(user!, selectedNetworkId);
                        return View(mikrotikServer);
                    }

                    DateTime now = DateTime.Now;
                    Network? companyNetwork = await _context.Networks
                        .FirstOrDefaultAsync(n => n.Id == companyNetworkId && n.ParentNetworkId == null);

                    if (companyNetwork == null)
                    {
                        ModelState.AddModelError(string.Empty, "تعذر تحديد حساب الشركة الرئيسي.");
                        await tx.RollbackAsync();
                        await RebuildCreateViewStateAsync(user!, selectedNetworkId);
                        return View(mikrotikServer);
                    }

                    if (shouldChargeNow && oneTimeChargeAmount > 0 && companyNetwork.Balance < oneTimeChargeAmount)
                    {
                        ModelState.AddModelError(string.Empty,
                            AppMessages.InsufficientBalance);
                        await tx.RollbackAsync();
                        await RebuildCreateViewStateAsync(user!, selectedNetworkId);
                        return View(mikrotikServer);
                    }

                    _context.Add(mikrotikServer);
                    await _context.SaveChangesAsync();

                    if (renewalServerPricing != null && renewalServerPricing.BillingPeriod != PricingBillingPeriod.OneTime)
                    {
                        await EnsureServerSubscriptionAsync(
                            companyNetworkId,
                            renewalServerPricing.BillingPeriod,
                            now,
                            HttpContext.RequestAborted);
                    }

                    if (shouldChargeNow && oneTimeChargeAmount > 0)
                    {
                        decimal previousBalance = companyNetwork.Balance;
                        companyNetwork.Balance -= oneTimeChargeAmount;
                        _context.NetworkWalletTransactions.Add(new NetworkWalletTransaction
                        {
                            NetworkId = companyNetworkId,
                            Type = NetworkWalletTransactionType.ServiceCharge,
                            SignedAmount = -oneTimeChargeAmount,
                            PreviousBalance = previousBalance,
                            NewBalance = companyNetwork.Balance,
                            CreatedByUserId = user!.Id,
                            CreatedAt = now,
                            Notes = $"إنشاء سيرفر إضافي: {mikrotikServer.Name} ({MikroTikServersFeatureKey} / {PricingBillingPeriod.OneTime} / {PricingChargeUnit.PerServer})"
                        });
                    }

                    await _context.SaveChangesAsync();
                    await tx.CommitAsync();

                    TempData["Success"] = AppMessages.OperationSuccess;
                    return RedirectToAction(nameof(Index));
                }
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(ex, "خطأ في حفظ بيانات الخادم");
                ModelState.AddModelError(string.Empty,
                    "تعذر الحفظ. تحقق من عدم تكرار نفس المضيف ونفس المنفذ في نفس الشبكة.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "خطأ غير متوقع");
                ModelState.AddModelError(string.Empty, AppMessages.UnexpectedError);
            }

            ApplicationUser? currentUser = await _userManager.GetUserAsync(User);
            int? currentNetworkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, currentUser);
            if (currentUser != null && currentNetworkId.HasValue)
            {
                await RebuildCreateViewStateAsync(currentUser, mikrotikServer.NetworkId ?? currentNetworkId.Value);
            }

            return View(mikrotikServer);
        }
    }
}
