using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services;

namespace RadaTik.Controllers
{

    /// <summary>
    /// لوحة تحكم مدير النظام - إحصائيات، طلبات الصيانة، نقاط التحصيل
    /// </summary>
    [Authorize(Roles = RoleNames.SystemAdministrator)]
    public partial class SystemAdminController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        ILogger<SystemAdminController> logger,
        IConfiguration configuration,
        IOnboardingChecklistService onboardingChecklistService,
        Services.SystemAdmin.ISystemAdminDashboardQueryService dashboardQueryService) : Controller
    {
        private sealed record MaintenanceCompletedTimingRow(DateTime RequestDate, DateTime? CompletedDate);

        private readonly ApplicationDbContext _context = context;
        private readonly UserManager<ApplicationUser> _userManager = userManager;
        private readonly ILogger<SystemAdminController> _logger = logger;
        private readonly IConfiguration _configuration = configuration;
        private readonly IOnboardingChecklistService _onboardingChecklistService = onboardingChecklistService;
        private readonly Services.SystemAdmin.ISystemAdminDashboardQueryService _dashboardQueryService = dashboardQueryService;

        /// <summary>
        /// الصفحة الرئيسية - تبويبات: لوحة التحكم، طلبات الصيانة، نقاط التحصيل
        /// </summary>
        public async Task<IActionResult> Index(string tab = "dashboard", double? slaHours = null)
        {
            string activeTab = string.IsNullOrEmpty(tab) ? "dashboard" : tab.ToLowerInvariant();
            ViewData["ActiveTab"] = activeTab;

            if (activeTab == "dashboard")
            {
                await LoadDashboardStats();
                await LoadOnboardingChecklistAsync();
                return View("Index");
            }
            if (activeTab == "maintenance")
            {
                double effectiveSlaHours = NormalizeSlaHours(
                    slaHours,
                    ReadMaintenanceSlaHoursFromConfig(defaultValue: 24));

                await LoadMaintenanceStats(effectiveSlaHours);
                return View("Index");
            }
            if (activeTab == "collectionpoints")
            {
                await LoadCollectionPointsData();
                return View("Index");
            }
            if (activeTab == "pricing")
            {
                return RedirectToAction("Index", "ServiceCatalog", new { area = "SystemAdmin" });
            }

            await LoadDashboardStats();
            await LoadOnboardingChecklistAsync();
            return View("Index");
        }

        private async Task LoadOnboardingChecklistAsync()
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return;
            }

            ViewBag.OnboardingChecklist = await _onboardingChecklistService.GetSystemChecklistAsync(user.Id);
        }

        private double ReadMaintenanceSlaHoursFromConfig(double defaultValue)
        {
            double? v = _configuration.GetValue<double?>("Maintenance:SlaHours");
            return NormalizeSlaHours(v, defaultValue);
        }

        private static double NormalizeSlaHours(double? value, double defaultValue)
        {
            if (!value.HasValue || double.IsNaN(value.Value) || double.IsInfinity(value.Value) || value.Value <= 0)
            {
                return defaultValue;
            }

            // Guard rails: 0.25h (15m) to 720h (30d)
            return Math.Clamp(value.Value, 0.25, 720);
        }

        /// <summary>
        /// إضافة سعر خدمة جديدة (GET)
        /// </summary>
        [HttpGet]
        public IActionResult CreatePricing() =>
            RedirectToAction("Index", "ServiceCatalog", new { area = "SystemAdmin" });

        /// <summary>
        /// إضافة سعر خدمة (POST)
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult CreatePricing(PricingItemType itemType, decimal amountSYP, decimal amountUSD, PricingBillingPeriod billingPeriod)
        {
            _logger.LogInformation("Legacy pricing endpoint CreatePricing is deprecated. Redirecting to ServiceCatalog.");
            return RedirectToAction("Index", "ServiceCatalog", new { area = "SystemAdmin" });
        }

        /// <summary>
        /// تحديث سعر خدمة (POST)
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult UpdatePricing(int id, PricingItemType itemType, decimal amountSYP, decimal amountUSD, PricingBillingPeriod billingPeriod)
        {
            _logger.LogInformation("Legacy pricing endpoint UpdatePricing is deprecated. Redirecting to ServiceCatalog.");
            return RedirectToAction("Index", "ServiceCatalog", new { area = "SystemAdmin" });
        }

        /// <summary>
        /// حذف سعر خدمة (GET تأكيد)
        /// </summary>
        [HttpGet]
        public IActionResult DeletePricing(int id)
        {
            _logger.LogInformation("Legacy pricing endpoint DeletePricing (GET) is deprecated. Redirecting to ServiceCatalog.");
            return RedirectToAction("Index", "ServiceCatalog", new { area = "SystemAdmin" });
        }

        /// <summary>
        /// حذف سعر خدمة (POST)
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult DeletePricingConfirm(int id)
        {
            _logger.LogInformation("Legacy pricing endpoint DeletePricingConfirm is deprecated. Redirecting to ServiceCatalog.");
            return RedirectToAction("Index", "ServiceCatalog", new { area = "SystemAdmin" });
        }

        /// <summary>
        /// حذف جميع أسعار الخدمات (POST)
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult DeleteAllPricingConfirm()
        {
            _logger.LogInformation("Legacy pricing endpoint DeleteAllPricingConfirm is deprecated. Redirecting to ServiceCatalog.");
            return RedirectToAction("Index", "ServiceCatalog", new { area = "SystemAdmin" });
        }
    }
}
