using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services.PriceOffers;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

[Area("CompanyAdmin")]
[Authorize(Roles = RoleNames.NetworkOrSystemAdministrator)]
[Authorize(Policy = FeaturePolicyProvider.PolicyPrefix + FeatureKeys.Profiles)]
public class PriceOffersController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ICompanyPriceOfferService _offers;
    private readonly IPriceOfferImageService _images;

    public PriceOffersController(
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager,
        ICompanyPriceOfferService offers,
        IPriceOfferImageService images)
    {
        _db = db;
        _userManager = userManager;
        _offers = offers;
        _images = images;
    }

    [HttpGet]
    [RequirePermission("PriceOffers.View")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        int? networkId = await CurrentNetworkIdAsync();
        if (!networkId.HasValue)
        {
            return NeedNetwork();
        }

        ViewData["Title"] = "عروض الأسعار";
        IReadOnlyList<CompanyPriceOffer> offers = await _offers.ListAsync(networkId.Value, ct);
        ViewBag.Templates = PriceOfferScenarioCatalog.All;
        return View(offers);
    }

    [HttpGet]
    [RequirePermission("PriceOffers.Manage")]
    public async Task<IActionResult> Create(string? scenario, int? expiryWindowDays, CancellationToken ct)
    {
        int? networkId = await CurrentNetworkIdAsync();
        if (!networkId.HasValue)
        {
            return NeedNetwork();
        }

        PriceOfferScenarioTemplate? template = ResolveTemplate(scenario);
        if (template == null)
        {
            TempData["Error"] = "اختر سيناريو عرضاً صالحاً.";
            return RedirectToAction(nameof(Index));
        }

        PriceOfferCreatePageModel? page = await _offers.BuildCreatePageAsync(
            networkId.Value,
            template.Scenario,
            expiryWindowDays,
            ct);
        if (page == null)
        {
            TempData["Error"] = "تعذر تجهيز نموذج العرض.";
            return RedirectToAction(nameof(Index));
        }

        ViewData["Title"] = "إنشاء عرض — " + template.TitleAr;
        return View(page);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequirePermission("PriceOffers.Manage")]
    public async Task<IActionResult> Create(
        CompanyPriceOfferScenario scenario,
        string title,
        DateTime? startsOn,
        DateTime? endsOn,
        decimal? discountPercent,
        decimal? fixedAmountSyp,
        decimal? unifiedPriceSyp,
        bool usePercentTopUp,
        bool usePercentPriceCut,
        bool applyToAllClients,
        int? expiryWindowDays,
        CompanyPriceOfferPrimaryAction? actionMode,
        bool createSocialPost,
        bool autoApplyToNewSubscribers,
        bool autoCloseRestorePrices,
        bool autoCloseUnsetVip,
        string? socialTopic,
        string? socialDetail,
        string? reason,
        int[]? clientIds,
        int[]? profileIds,
        bool applyImmediately,
        IFormFile? offerImage,
        CancellationToken ct)
    {
        int? networkId = await CurrentNetworkIdAsync();
        if (!networkId.HasValue)
        {
            return NeedNetwork();
        }

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction("Login", "Account", new { area = "" });
        }

        PriceOfferOperationResult result = await _offers.CreateAsync(
            networkId.Value,
            new PriceOfferCreateCommand
            {
                Scenario = scenario,
                Title = title,
                StartsOn = startsOn,
                EndsOn = endsOn,
                DiscountPercent = discountPercent,
                FixedAmountSyp = fixedAmountSyp,
                UnifiedPriceSyp = unifiedPriceSyp,
                UsePercentTopUp = usePercentTopUp,
                UsePercentPriceCut = usePercentPriceCut,
                ApplyToAllClients = applyToAllClients,
                ExpiryWindowDays = expiryWindowDays,
                ActionMode = actionMode,
                CreateSocialPost = createSocialPost,
                AutoApplyToNewSubscribers = scenario == CompanyPriceOfferScenario.NewSubscriber
                    && autoApplyToNewSubscribers,
                AutoCloseRestorePrices = autoCloseRestorePrices,
                AutoCloseUnsetVip = autoCloseUnsetVip,
                SocialTopic = socialTopic,
                SocialDetail = socialDetail,
                Reason = reason,
                ClientIds = clientIds,
                ProfileIds = profileIds,
                ApplyImmediately = applyImmediately,
                ActorUserId = user.Id,
                ActorDisplayName = user.FullName ?? user.UserName
            },
            ct);

        if (!result.Success)
        {
            TempData["Error"] = result.Message;
            return RedirectToAction(nameof(Create), new
            {
                scenario = PriceOfferScenarioCatalog.Get(scenario)?.Key ?? ((int)scenario).ToString(),
                expiryWindowDays
            });
        }

        if (result.OfferId.HasValue && offerImage is { Length: > 0 })
        {
            string? imageError = await AttachImageAsync(result.OfferId.Value, offerImage, ct);
            if (imageError != null)
            {
                TempData["Error"] = $"{result.Message} — لكن رفع الصورة فشل: {imageError}";
                return RedirectToAction(nameof(Details), new { id = result.OfferId });
            }
        }

        TempData["Success"] = result.Message;
        return RedirectToAction(nameof(Details), new { id = result.OfferId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequirePermission("PriceOffers.Manage")]
    public async Task<IActionResult> UploadImage(int id, IFormFile? offerImage, CancellationToken ct)
    {
        int? networkId = await CurrentNetworkIdAsync();
        if (!networkId.HasValue)
        {
            return NeedNetwork();
        }

        if (offerImage == null || offerImage.Length <= 0)
        {
            TempData["Error"] = "اختر صورة للعرض.";
            return RedirectToAction(nameof(Details), new { id });
        }

        string? error = await AttachImageAsync(id, offerImage, ct);
        TempData[error == null ? "Success" : "Error"] = error == null
            ? "تم حفظ صورة العرض. ستظهر للمشترك على بطاقة العرض."
            : error;
        return RedirectToAction(nameof(Details), new { id });
    }

    private async Task<string?> AttachImageAsync(int offerId, IFormFile offerImage, CancellationToken ct)
    {
        CompanyPriceOffer? offer = await _db.CompanyPriceOffers.FirstOrDefaultAsync(o => o.Id == offerId, ct);
        if (offer == null)
        {
            return "العرض غير موجود.";
        }

        (bool ok, string? relativePath, string? error) = await _images.SaveAsync(
            offer.CompanyNetworkId,
            offer.Id,
            offerImage,
            ct);
        if (!ok || string.IsNullOrWhiteSpace(relativePath))
        {
            return error ?? "تعذر حفظ الصورة.";
        }

        if (!string.IsNullOrWhiteSpace(offer.ImagePath))
        {
            _images.TryDelete(offer.ImagePath);
        }

        offer.ImagePath = relativePath;
        await _db.SaveChangesAsync(ct);
        return null;
    }

    [HttpGet]
    [RequirePermission("PriceOffers.View")]
    public async Task<IActionResult> Details(int id, CancellationToken ct)
    {
        int? networkId = await CurrentNetworkIdAsync();
        if (!networkId.HasValue)
        {
            return NeedNetwork();
        }

        PriceOfferDetailsPageModel? page = await _offers.GetDetailsAsync(networkId.Value, id, ct);
        if (page == null)
        {
            return NotFound();
        }

        ViewData["Title"] = "تفاصيل العرض — " + page.Offer.Title;
        return View(page);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequirePermission("PriceOffers.Manage")]
    public async Task<IActionResult> Apply(int id, CancellationToken ct)
    {
        int? networkId = await CurrentNetworkIdAsync();
        if (!networkId.HasValue)
        {
            return NeedNetwork();
        }

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction("Login", "Account", new { area = "" });
        }

        PriceOfferOperationResult result = await _offers.ApplyAsync(
            networkId.Value,
            id,
            user.Id,
            user.FullName ?? user.UserName,
            ct);

        TempData[result.Success ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequirePermission("PriceOffers.Manage")]
    public async Task<IActionResult> Close(
        int id,
        bool restoreProfilePrices = true,
        bool unsetVip = false,
        CancellationToken ct = default)
    {
        int? networkId = await CurrentNetworkIdAsync();
        if (!networkId.HasValue)
        {
            return NeedNetwork();
        }

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction("Login", "Account", new { area = "" });
        }

        PriceOfferOperationResult result = await _offers.CloseAsync(
            networkId.Value,
            id,
            restoreProfilePrices,
            unsetVip,
            user.Id,
            user.FullName ?? user.UserName,
            ct);

        TempData[result.Success ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequirePermission("PriceOffers.Manage")]
    public async Task<IActionResult> Hide(int id, CancellationToken ct = default)
    {
        int? networkId = await CurrentNetworkIdAsync();
        if (!networkId.HasValue)
        {
            return NeedNetwork();
        }

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction("Login", "Account", new { area = "" });
        }

        PriceOfferOperationResult result = await _offers.HideAsync(
            networkId.Value,
            id,
            user.Id,
            user.FullName ?? user.UserName,
            ct);

        TempData[result.Success ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequirePermission("PriceOffers.Manage")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct = default)
    {
        int? networkId = await CurrentNetworkIdAsync();
        if (!networkId.HasValue)
        {
            return NeedNetwork();
        }

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction("Login", "Account", new { area = "" });
        }

        PriceOfferOperationResult result = await _offers.DeleteAsync(
            networkId.Value,
            id,
            user.Id,
            user.FullName ?? user.UserName,
            ct);

        if (result.Success && !string.IsNullOrWhiteSpace(result.DeletedImagePath))
        {
            _images.TryDelete(result.DeletedImagePath);
        }

        TempData[result.Success ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(Index));
    }

    private static PriceOfferScenarioTemplate? ResolveTemplate(string? scenario)
    {
        PriceOfferScenarioTemplate? template = PriceOfferScenarioCatalog.GetByKey(scenario);
        if (template != null)
        {
            return template;
        }

        if (int.TryParse(scenario, out int scenarioInt)
            && Enum.IsDefined(typeof(CompanyPriceOfferScenario), scenarioInt))
        {
            return PriceOfferScenarioCatalog.Get((CompanyPriceOfferScenario)scenarioInt);
        }

        return null;
    }

    private async Task<int?> CurrentNetworkIdAsync()
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        return NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
    }

    private IActionResult NeedNetwork()
    {
        TempData["Error"] = "يرجى اختيار الشبكة أولاً.";
        return RedirectToAction("Index", "Network");
    }
}
