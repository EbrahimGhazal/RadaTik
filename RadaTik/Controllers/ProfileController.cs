using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RadaTik.Constants;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services;
using RadaTik.Services.PricingPreview;
using RadaTik.Domain.Profiles;
using RadaTik.Services.Profiles;
using RadaTik.Helpers;
using RadaTik.Security;
using RadaTik.ViewModels.Profile;
using RadaTik.Dtos.MikroTik;
using System;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.ComponentModel;
using System.Reflection;

namespace RadaTik.Controllers
{

    [Authorize(Roles = RoleNames.NetworkOrSystemAdministrator)]
    public partial class ProfileController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly IMikroTikProfilesService _mikroTikService;
        private readonly ILogger<ProfileController> _logger;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly ICreatePricingPreviewService _pricingPreviewService;
        private readonly ICompanyProfileCatalogService _catalogService;
        private readonly IProfileImportPricingService _profileImportPricing;
        private readonly IProfileListQueryService _profileListQuery;
        private readonly IProfileImportPreviewService _profileImportPreview;
        private readonly IProfileFormViewDataService _profileFormViewData;
        private readonly IProfileCompanyWalletService _profileCompanyWallet;
        private readonly IProfileMikroTikSyncOrchestrator _profileMikroTikSync;
        private readonly IProfileBulkPricingService _profileBulkPricing;
        private readonly IProfileSubscriberVisibilityService _profileSubscriberVisibility;

        public ProfileController(
            ApplicationDbContext context,
            IMikroTikProfilesService mikroTikService,
            ILogger<ProfileController> logger,
            UserManager<ApplicationUser> userManager,
            ICreatePricingPreviewService pricingPreviewService,
            ICompanyProfileCatalogService catalogService,
            IProfileImportPricingService profileImportPricing,
            IProfileListQueryService profileListQuery,
            IProfileImportPreviewService profileImportPreview,
            IProfileFormViewDataService profileFormViewData,
            IProfileCompanyWalletService profileCompanyWallet,
            IProfileMikroTikSyncOrchestrator profileMikroTikSync,
            IProfileBulkPricingService profileBulkPricing,
            IProfileSubscriberVisibilityService profileSubscriberVisibility)
        {
            _context = context;
            _mikroTikService = mikroTikService;
            _logger = logger;
            _userManager = userManager;
            _pricingPreviewService = pricingPreviewService;
            _catalogService = catalogService;
            _profileImportPricing = profileImportPricing;
            _profileListQuery = profileListQuery;
            _profileImportPreview = profileImportPreview;
            _profileFormViewData = profileFormViewData;
            _profileCompanyWallet = profileCompanyWallet;
            _profileMikroTikSync = profileMikroTikSync;
            _profileBulkPricing = profileBulkPricing;
            _profileSubscriberVisibility = profileSubscriberVisibility;
        }

        // GET: Profile/Index
        public async Task<IActionResult> Index(int? serverId = null)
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

                ProfileIndexPageModel? page = await _profileListQuery.BuildIndexPageAsync(networkId.Value, serverId);
                if (page == null)
                {
                    TempData["Error"] = AppMessages.SelectNetworkFirst;
                    return RedirectToAction("Index", "Network");
                }

                ViewBag.MikroTikServers = page.Servers;
                ViewBag.SelectedServerId = page.SelectedServerId;
                ViewBag.ProfileImportUnitPrice = page.ProfileImportUnitPrice;
                ViewBag.CompanyCatalogs = page.CompanyCatalogs;
                ViewBag.TotalProfiles = page.TotalProfiles;
                ViewBag.ActiveProfiles = page.ActiveProfiles;
                ViewBag.SyncedProfiles = page.SyncedProfiles;

                return View(page.Profiles.ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ خطأ في جلب قائمة البروفايلات");
                TempData["ErrorMessage"] = MikroTikProfileErrorFormatter.Format("خطأ في جلب البيانات", ex);
                return View(new List<Profile>());
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetImportPreviewData(int serverId)
        {
            try
            {
                ApplicationUser? user = await _userManager.GetUserAsync(User);
                int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
                if (!networkId.HasValue)
                {
                    return Json(new { success = false, message = "يرجى تحديد شبكة أولاً." });
                }

                ProfileImportPreviewJsonModel preview =
                    await _profileImportPreview.BuildImportPreviewJsonAsync(serverId, networkId.Value);
                if (!preview.Success)
                {
                    return Json(new { success = false, message = preview.Message });
                }

                return Json(new
                {
                    success = true,
                    serverId = preview.ServerId,
                    totalProfiles = preview.TotalProfiles,
                    importableProfiles = preview.ImportableProfiles,
                    unitPrice = preview.UnitPrice,
                    totalCharge = preview.TotalCharge,
                    walletBalance = preview.WalletBalance
                });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "تعذر جلب معاينة استيراد البروفايلات");
                return Json(new
                {
                    success = false,
                    message = MikroTikProfileErrorFormatter.Format("تعذر جلب معاينة الاستيراد", ex)
                });
            }
        }

        // GET: Profile/Details/5
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null)
            {
                TempData["ErrorMessage"] = "لم يتم تحديد بروفايل";
                return RedirectToAction(nameof(Index));
            }

            try
            {
                ApplicationUser? user = await _userManager.GetUserAsync(User);
                int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

                if (!networkId.HasValue)
                {
                    TempData["Error"] = AppMessages.SelectNetworkFirst;
                    return RedirectToAction("Index", "Network");
                }

                Profile? profile = await _context.Profiles
                    .Where(p => p.NetworkId == networkId.Value)
                    .Include(p => p.MikroTikServer)
                    .Include(p => p.Clients)
                    .Include(p => p.ProfilePriceHistories)
                    .FirstOrDefaultAsync(m => m.Id == id);

                if (profile == null)
                {
                    TempData["ErrorMessage"] = "البروفايل المطلوب غير موجود";
                    return RedirectToAction(nameof(Index));
                }

                // جلب معلومات إضافية من MikroTik إذا كان البروفايل متزامناً
                if (profile.IsSyncedWithMikroTik && profile.MikroTikServerId > 0)
                {
                    try
                    {
                        MikroTikProfileInfo mtInfo = await _mikroTikService.GetProfileFromMikroTik(
                            profile.MikroTikServerId,
                            profile.MikroTikProfileId ?? profile.Name);

                        ViewBag.MikroTikInfo = mtInfo;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "⚠️ تعذر جلب معلومات البروفايل من MikroTik: {ErrorMessage}", ex.Message);
                        ViewBag.MikroTikError = MikroTikProfileErrorFormatter.Format("تعذر جلب معلومات البروفايل من MikroTik", ex);
                    }
                }

                return View(profile);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ خطأ في عرض تفاصيل البروفايل {ProfileId}", id);
                TempData["ErrorMessage"] = MikroTikProfileErrorFormatter.Format("خطأ في عرض التفاصيل", ex);
                return RedirectToAction(nameof(Index));
            }
        }

        // GET: Profile/Create
        public async Task<IActionResult> Create(int? serverId = null)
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

                if (serverId is > 0)
                {
                    ViewBag.SelectedDeployServerIds = new[] { serverId.Value };
                }

                await LoadCreateViewData();

                // إضافة قيم افتراضية لـ ViewData
                ViewData["DefaultDownloadSpeed"] = 10;
                ViewData["DefaultUploadSpeed"] = 10;
                ViewData["DefaultPrice"] = 100;

                // إضافة قيم Enum لـ ViewData
                ViewData["ProfileTypes"] = Enum.GetValues<ProfileType>()
                    .Select(e => new
                    {
                        Value = e,
                        Text = e.ToString(),
                        Description = GetEnumDescription(e)
                    })
                    .ToList();

                ViewData["BillingCycles"] = Enum.GetValues<BillingCycle>()
                    .Select(e => new
                    {
                        Value = e,
                        Text = e.ToString(),
                        Description = GetEnumDescription(e)
                    })
                    .ToList();

                return View();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ خطأ في تحميل صفحة إنشاء بروفايل");
                TempData["ErrorMessage"] = MikroTikProfileErrorFormatter.Format("خطأ في تحميل الصفحة", ex);
                return RedirectToAction(nameof(Index));
            }
        }

        // POST: Profile/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Profile profile, int[]? deployToServerIds)
        {
            try
            {
                int[] serverIds = deployToServerIds?.Where(id => id > 0).Distinct().ToArray() ?? Array.Empty<int>();
                if (serverIds.Length > 0)
                {
                    profile.MikroTikServerId = serverIds[0];
                }

                if (!ModelState.IsValid)
                {
                    await LoadCreateViewData();
                    ViewBag.SelectedDeployServerIds = serverIds;
                    return View(profile);
                }

                ApplicationUser? user = await _userManager.GetUserAsync(User);
                int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

                if (!networkId.HasValue)
                {
                    TempData["Error"] = AppMessages.SelectNetworkFirst;
                    await LoadCreateViewData();
                    return View(profile);
                }

                if (serverIds.Length == 0)
                {
                    ModelState.AddModelError(string.Empty, "اختر سيرفراً واحداً على الأقل لنشر البروفايل.");
                    await LoadCreateViewData();
                    ViewBag.SelectedDeployServerIds = serverIds;
                    return View(profile);
                }

                profile.VATPercentage = await _profileCompanyWallet.ResolveSystemProfileVatPercentageAsync();

                Network? selectedNetwork = await _context.Networks.AsNoTracking().FirstOrDefaultAsync(n => n.Id == networkId.Value);
                int companyNetworkId = selectedNetwork?.ParentNetworkId ?? networkId.Value;
                ProfileImportChargeEstimate createCharge =
                    await _profileImportPricing.CalculateProfileChargeAsync(companyNetworkId, serverIds.Length);
                if (!createCharge.HasSufficientBalance)
                {
                    ModelState.AddModelError(string.Empty,
                        $"لا يمكن إضافة البروفايل حالياً: الرصيد الحالي ({createCharge.WalletBalance:N2}) أقل من المبلغ المطلوب ({createCharge.TotalCharge:N2}) ل.س.ج ({serverIds.Length} سيرفر).");
                    await LoadCreateViewData();
                    ViewBag.SelectedDeployServerIds = serverIds;
                    return View(profile);
                }

                CompanyProfileCatalogService.CatalogOperationResult result =
                    await _catalogService.CreateCatalogAndDeployAsync(profile, serverIds, networkId.Value);

                if (!result.Success)
                {
                    if (result.CatalogId.HasValue)
                    {
                        TempData["InfoMessage"] = result.ErrorMessage;
                        return RedirectToAction(nameof(Deploy), new { id = result.CatalogId.Value });
                    }

                    ModelState.AddModelError(string.Empty, result.ErrorMessage ?? "فشل إنشاء البروفايل.");
                    await LoadCreateViewData();
                    ViewBag.SelectedDeployServerIds = serverIds;
                    return View(profile);
                }

                decimal chargedAmount = await _profileCompanyWallet.ChargeCompanyForProfileUnitsAsync(
                    companyNetworkId,
                    user!.Id,
                    result.DeployedCount,
                    $"خصم إضافة بروفايل «{profile.Name}» على {result.DeployedCount} سيرفر");

                TempData["SuccessMessage"] = chargedAmount > 0m
                    ? $"تم إنشاء بروفايل الشركة «{profile.Name}» ونشره على {result.DeployedCount} سيرفر، وتم خصم {chargedAmount:N2} ل.س.ج."
                    : $"تم إنشاء بروفايل الشركة «{profile.Name}» ونشره على {result.DeployedCount} سيرفر.";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ خطأ في إنشاء البروفايل: {ErrorMessage}", ex.Message);
                TempData["ErrorMessage"] = MikroTikProfileErrorFormatter.Format("فشل إنشاء البروفايل", ex);

                await LoadCreateViewData();
                return View(profile);
            }
        }
    }
}
