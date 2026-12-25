using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RadaTik.Areas.SystemAdmin.ViewModels;
using global::RadaTik.Constants;
using global::RadaTik.Data;
using global::RadaTik.Helpers;
using global::RadaTik.Models;
using global::RadaTik.Security;
using global::RadaTik.Services;
using global::RadaTik.Services.SystemAdminPricing;

namespace RadaTik.Areas.SystemAdmin.Controllers
{

    [Area("SystemAdmin")]
    [Authorize(Roles = RoleNames.SystemAdministrator)]
    public partial class ServiceCatalogController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<ServiceCatalogController> _logger;
        private readonly IRecurringServicePricingHandlerResolver _recurringPricingHandlerResolver;
        private readonly IStandaloneServicePricingHandlerResolver _standalonePricingHandlerResolver;
        private readonly IServiceCatalogSnapshotProvider _serviceCatalogSnapshotProvider;
        private readonly ISystemAdminPricingReadinessService _pricingReadiness;

        public ServiceCatalogController(
            ApplicationDbContext context,
            ILogger<ServiceCatalogController> logger,
            IRecurringServicePricingHandlerResolver recurringPricingHandlerResolver,
            IStandaloneServicePricingHandlerResolver standalonePricingHandlerResolver,
            IServiceCatalogSnapshotProvider serviceCatalogSnapshotProvider,
            ISystemAdminPricingReadinessService pricingReadiness)
        {
            _context = context;
            _logger = logger;
            _recurringPricingHandlerResolver = recurringPricingHandlerResolver;
            _standalonePricingHandlerResolver = standalonePricingHandlerResolver;
            _serviceCatalogSnapshotProvider = serviceCatalogSnapshotProvider;
            _pricingReadiness = pricingReadiness;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            ViewData["Title"] = "كتالوج الخدمات";

            SystemAdminPricingReadiness readiness = await _pricingReadiness.EvaluateAsync();
            ViewBag.PricingSetupIncomplete = !readiness.IsComplete;
            ViewBag.PricingSetupMissingCount = readiness.MissingItems.Count;
            ViewBag.PricingReadinessConfigured = readiness.ConfiguredCount;
            ViewBag.PricingReadinessTotal = readiness.TotalRequired;

            ServiceCatalogSnapshot snapshot = await _serviceCatalogSnapshotProvider.BuildAsync();
            ServiceCatalogPageViewModel model = new ServiceCatalogPageViewModel
            {
                DocumentationItems = snapshot.Documentation
                    .Select(d => new ServiceCatalogDocumentationItemViewModel
                    {
                        FeatureKey = d.FeatureKey,
                        DisplayName = d.DisplayName,
                        Category = d.Category,
                        Description = d.Description,
                        DetailHtml = d.DetailHtml,
                        PricingPolicyHtml = d.PricingPolicyHtml,
                        RenewalPolicyHtml = d.RenewalPolicyHtml,
                        PricingPlansSummaryHtml = d.PricingPlansSummaryHtml,
                        SuggestedRenewalPolicyHtml = d.SuggestedRenewalPolicyHtml
                    })
                    .ToList(),
                Items = snapshot.Items,
                NetworkPricing = MapPricing(snapshot.NetworkPricing),
                ServerPricing = MapPricing(snapshot.ServerPricing),
                SectorPricing = MapPricing(snapshot.SectorPricing),
                ReceiverPricing = MapPricing(snapshot.ReceiverPricing),
                ClientPricing = MapPricing(snapshot.ClientPricing),
                UserPricing = MapPricing(snapshot.UserPricing),
                SpeedProfilePricing = MapPricing(snapshot.SpeedProfilePricing),
                WarehousePricing = MapPricing(snapshot.WarehousePricing),
                MoneyDiaryPricing = MapPricing(snapshot.MoneyDiaryPricing),
                PayrollPricing = MapPricing(snapshot.PayrollPricing),
                ErpPricing = MapPricing(snapshot.ErpPricing),
                MikroTikProgrammingPricing = MapPricing(snapshot.MikroTikProgrammingPricing),
                ReportPricing = new ServicePricingCardViewModel
                {
                    ServiceName = "التقارير",
                    Description = "توليد/إنشاء تقرير من مدير الشركة مع خصم مباشر حسب السعر المحدد من مدير النظام.",
                    InitialPriceSyp = snapshot.ReportPricing.InitialPriceSyp,
                    RenewalBillingPeriod = PricingBillingPeriod.OneTime,
                    RenewalPricePerUnitSyp = 0m,
                    HasInitialPricing = snapshot.ReportPricing.HasInitialPricing,
                    HasRenewalPricing = false
                },
                ProfilePriceTax = new FlatServicePriceViewModel
                {
                    ServiceName = "ضريبة سعر البروفايل",
                    Description = "نسبة الضريبة المئوية التي تطبق تلقائياً على سعر البروفايل عند إدخاله من مدير الشركة.",
                    Price = snapshot.ProfilePriceTax,
                    HasPricing = snapshot.HasProfilePriceTax
                },
                MaintenanceCommission = new MaintenanceCommissionSettingsViewModel
                {
                    ServiceName = "عمولة طلبات الصيانة",
                    Description = "تُضاف تلقائياً إلى إجمالي فاتورة الصيانة على العميل.",
                    CommissionMode = snapshot.MaintenanceCommissionMode,
                    CommissionValue = snapshot.MaintenanceCommissionValue
                }
            };
            return View(model);
        }

        private static ServicePricingCardViewModel MapPricing(RecurringServiceSnapshot s) => new()
        {
            ServiceName = s.ServiceName,
            Description = s.Description,
            InitialPriceSyp = s.InitialPriceSyp,
            RenewalBillingPeriod = s.RenewalBillingPeriod,
            RenewalPricePerUnitSyp = s.RenewalPricePerUnitSyp,
            HasInitialPricing = s.HasInitialPricing,
            HasRenewalPricing = s.HasRenewalPricing,
            FreeInitialUnits = s.FreeInitialUnits,
            FreeRenewalUnits = s.FreeRenewalUnits
        };

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateNetworkPricing(
            decimal initialPriceSyp,
            PricingBillingPeriod renewalBillingPeriod,
            decimal renewalPricePerUnitSyp,
            int freeInitialUnits = 0,
            int freeRenewalUnits = 0)
        {
            return await UpdateRecurringServicePricingAsync(
                RecurringPricingHandlerKeys.Networks,
                initialPriceSyp,
                renewalBillingPeriod,
                renewalPricePerUnitSyp,
                freeInitialUnits,
                freeRenewalUnits);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateServerPricing(
            decimal initialPriceSyp,
            PricingBillingPeriod renewalBillingPeriod,
            decimal renewalPricePerUnitSyp,
            int freeInitialUnits = 0,
            int freeRenewalUnits = 0)
        {
            return await UpdateRecurringServicePricingAsync(
                RecurringPricingHandlerKeys.Servers,
                initialPriceSyp,
                renewalBillingPeriod,
                renewalPricePerUnitSyp,
                freeInitialUnits,
                freeRenewalUnits);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateSectorPricing(
            decimal initialPriceSyp,
            PricingBillingPeriod renewalBillingPeriod,
            decimal renewalPricePerUnitSyp,
            int freeInitialUnits = 0,
            int freeRenewalUnits = 0)
        {
            return await UpdateRecurringServicePricingAsync(
                RecurringPricingHandlerKeys.Sectors,
                initialPriceSyp,
                renewalBillingPeriod,
                renewalPricePerUnitSyp,
                freeInitialUnits,
                freeRenewalUnits);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateReceiverPricing(
            decimal initialPriceSyp,
            PricingBillingPeriod renewalBillingPeriod,
            decimal renewalPricePerUnitSyp,
            int freeInitialUnits = 0,
            int freeRenewalUnits = 0)
        {
            return await UpdateRecurringServicePricingAsync(
                RecurringPricingHandlerKeys.Receivers,
                initialPriceSyp,
                renewalBillingPeriod,
                renewalPricePerUnitSyp,
                freeInitialUnits,
                freeRenewalUnits);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateClientPricing(
            decimal initialPriceSyp,
            PricingBillingPeriod renewalBillingPeriod,
            decimal renewalPricePerUnitSyp,
            int freeInitialUnits = 0,
            int freeRenewalUnits = 0)
        {
            return await UpdateRecurringServicePricingAsync(
                RecurringPricingHandlerKeys.Clients,
                initialPriceSyp,
                renewalBillingPeriod,
                renewalPricePerUnitSyp,
                freeInitialUnits,
                freeRenewalUnits);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateUserPricing(
            decimal initialPriceSyp,
            PricingBillingPeriod renewalBillingPeriod,
            decimal renewalPricePerUnitSyp,
            int freeInitialUnits = 0,
            int freeRenewalUnits = 0)
        {
            return await UpdateRecurringServicePricingAsync(
                RecurringPricingHandlerKeys.Users,
                initialPriceSyp,
                renewalBillingPeriod,
                renewalPricePerUnitSyp,
                freeInitialUnits,
                freeRenewalUnits);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateSpeedProfilePricing(
            decimal initialPriceSyp,
            PricingBillingPeriod renewalBillingPeriod,
            decimal renewalPricePerUnitSyp,
            int freeInitialUnits = 0,
            int freeRenewalUnits = 0)
        {
            return await UpdateRecurringServicePricingAsync(
                RecurringPricingHandlerKeys.SpeedProfiles,
                initialPriceSyp,
                renewalBillingPeriod,
                renewalPricePerUnitSyp,
                freeInitialUnits,
                freeRenewalUnits);
        }

        private async Task<IActionResult> UpdateRecurringServicePricingAsync(
            string handlerKey,
            decimal initialPriceSyp,
            PricingBillingPeriod renewalBillingPeriod,
            decimal renewalPricePerUnitSyp,
            int freeInitialUnits,
            int freeRenewalUnits)
        {
            if (!_recurringPricingHandlerResolver.TryResolve(handlerKey, out IRecurringServicePricingHandler? handler) || handler == null)
            {
                TempData["Error"] = "تعذر تحميل معالج التسعير لهذه الخدمة.";
                return RedirectToAction(nameof(Index));
            }

            RecurringPricingUpdateResult result = await handler.UpdateAsync(new RecurringPricingUpdateInput
            {
                InitialPriceSyp = initialPriceSyp,
                RenewalBillingPeriod = renewalBillingPeriod,
                RenewalPricePerUnitSyp = renewalPricePerUnitSyp,
                FreeInitialUnits = freeInitialUnits,
                FreeRenewalUnits = freeRenewalUnits
            });

            TempData[result.Success ? "Success" : "Error"] = result.Message;
            return RedirectToAction(nameof(Index));
        }

        private async Task<IActionResult> UpdateReportPricingAsync(decimal initialPriceSyp)
        {
            if (!_standalonePricingHandlerResolver.TryResolveReport(out IReportPricingHandler? handler) || handler == null)
            {
                TempData["Error"] = "تعذر تحميل معالج تسعير التقارير.";
                return RedirectToAction(nameof(Index));
            }

            StandalonePricingUpdateResult result = await handler.UpdateAsync(initialPriceSyp);
            TempData[result.Success ? "Success" : "Error"] = result.Message;
            return RedirectToAction(nameof(Index));
        }

        private async Task<IActionResult> UpdateProfileTaxPricingAsync(decimal taxPercentage)
        {
            if (!_standalonePricingHandlerResolver.TryResolveProfileTax(out IProfileTaxPricingHandler? handler) || handler == null)
            {
                TempData["Error"] = "تعذر تحميل معالج ضريبة سعر البروفايل.";
                return RedirectToAction(nameof(Index));
            }

            StandalonePricingUpdateResult result = await handler.UpdateAsync(taxPercentage);
            TempData[result.Success ? "Success" : "Error"] = result.Message;
            return RedirectToAction(nameof(Index));
        }

        private async Task<IActionResult> UpdateMaintenanceCommissionPricingAsync(
            MaintenanceCommissionMode commissionMode,
            decimal commissionValue)
        {
            if (!_standalonePricingHandlerResolver.TryResolveMaintenanceCommission(out IMaintenanceCommissionPricingHandler? handler) || handler == null)
            {
                TempData["Error"] = "تعذر تحميل معالج عمولة الصيانة.";
                return RedirectToAction(nameof(Index));
            }

            StandalonePricingUpdateResult result = await handler.UpdateAsync(commissionMode, commissionValue);
            TempData[result.Success ? "Success" : "Error"] = result.Message;
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateReportPricing(decimal initialPriceSyp)
        {
            return await UpdateReportPricingAsync(initialPriceSyp);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateProfilePriceTax(decimal taxPercentage)
        {
            return await UpdateProfileTaxPricingAsync(taxPercentage);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateMaintenanceCommissionPricing(
            MaintenanceCommissionMode commissionMode,
            decimal commissionValue)
        {
            return await UpdateMaintenanceCommissionPricingAsync(commissionMode, commissionValue);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveDocumentation()
        {
            DateTime now = DateTime.UtcNow;
            foreach (FeatureCatalog.FeatureDefinition def in FeatureCatalog.All)
            {
                string safeKey = SanitizeFormKey(def.Key);
                string? detail = Request.Form[$"DocDetail_{safeKey}"].ToString();
                string? pricingPolicy = Request.Form[$"DocPricing_{safeKey}"].ToString();
                string? renewalPolicy = Request.Form[$"DocRenewal_{safeKey}"].ToString();

                FeaturePublicInfo? row = await _context.FeaturePublicInfos
                    .FirstOrDefaultAsync(f => f.FeatureKey == def.Key);

                if (row == null)
                {
                    row = new FeaturePublicInfo { FeatureKey = def.Key };
                    _context.FeaturePublicInfos.Add(row);
                }

                row.DetailHtml = string.IsNullOrWhiteSpace(detail) ? null : detail.Trim();
                row.PricingPolicyHtml = string.IsNullOrWhiteSpace(pricingPolicy) ? null : pricingPolicy.Trim();
                row.RenewalPolicyHtml = string.IsNullOrWhiteSpace(renewalPolicy) ? null : renewalPolicy.Trim();
                row.UpdatedAt = now;
            }

            await _context.SaveChangesAsync();
            TempData["Success"] = "تم حفظ توثيق الخدمات (الشرح وسياسات التسعير والتجديد).";
            return RedirectToAction(nameof(Index), new { docSaved = 1 });
        }

        private static string SanitizeFormKey(string featureKey) =>
            new string(featureKey.Select(ch => char.IsLetterOrDigit(ch) ? ch : '_').ToArray());
    }
}
