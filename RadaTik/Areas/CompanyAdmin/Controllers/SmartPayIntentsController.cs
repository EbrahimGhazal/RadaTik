using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RadaTik.Constants;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Models.Business;
using RadaTik.Security;
using RadaTik.Services.Payments;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

[Area("CompanyAdmin")]
[Authorize(Roles = RoleNames.NetworkOrSystemAdministrator)]
public class SmartPayIntentsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IPaymentSettlementService _settlement;
    private readonly ISmartPaySettingsService _smartPaySettings;
    private readonly ICollectionCommissionEstimateService _commissionEstimate;

    public SmartPayIntentsController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        IPaymentSettlementService settlement,
        ISmartPaySettingsService smartPaySettings,
        ICollectionCommissionEstimateService commissionEstimate)
    {
        _context = context;
        _userManager = userManager;
        _settlement = settlement;
        _smartPaySettings = smartPaySettings;
        _commissionEstimate = commissionEstimate;
    }

    [HttpGet]
    public async Task<IActionResult> Index(ClientPaymentIntentStatus? status = null, int? focus = null)
    {
        ViewData["Title"] = "شام كاش الذكي — طلبات الدفع";

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction("Login", "Account", new { area = "" });
        }

        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToAction("Index", "Network", new { area = "CompanyAdmin" });
        }

        Network? network = await _context.Networks.AsNoTracking().FirstOrDefaultAsync(n => n.Id == networkId.Value);
        int companyNetworkId = network?.ParentNetworkId ?? networkId.Value;
        List<int> scopeIds = await PricingChargeHelper.GetCompanyScopeNetworkIdsAsync(_context, companyNetworkId);

        IQueryable<ClientPaymentIntent> query = _context.ClientPaymentIntents
            .AsNoTracking()
            .Include(i => i.Client)
            .Include(i => i.ProcessedByUser)
            .Where(i =>
                scopeIds.Contains(i.NetworkId) &&
                i.RecipientTarget == ClientWalletTopUpRecipientTarget.CompanyManager);

        if (status.HasValue)
        {
            query = query.Where(i => i.Status == status.Value);
        }

        List<ClientPaymentIntent> items = await query
            .OrderByDescending(i => i.CreatedAt)
            .Take(500)
            .ToListAsync();

        ViewBag.SelectedStatus = status;
        ViewBag.FocusIntentId = focus;
        ViewBag.PendingCount = await _context.ClientPaymentIntents.CountAsync(i =>
            scopeIds.Contains(i.NetworkId) &&
            i.RecipientTarget == ClientWalletTopUpRecipientTarget.CompanyManager &&
            i.Status == ClientPaymentIntentStatus.AwaitingReview);
        ViewBag.CompanyName = network?.Name ?? "";
        ViewBag.AmountToleranceSyp = SmartPayAmountRules.MatchToleranceSyp;
        CollectionCommissionEstimate commissionBase = await _commissionEstimate.EstimateAsync(0m);
        ViewBag.CommissionPercent = commissionBase.Percent;
        ViewBag.CommissionHasPricing = commissionBase.HasPricing;

        return View(items);
    }

    [HttpGet]
    public async Task<IActionResult> Settings()
    {
        ViewData["Title"] = "إعدادات الدفع والتجديد";

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction("Login", "Account", new { area = "" });
        }

        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToAction("Index", "Network", new { area = "CompanyAdmin" });
        }

        Network? network = await _context.Networks.AsNoTracking().FirstOrDefaultAsync(n => n.Id == networkId.Value);
        int companyNetworkId = network?.ParentNetworkId ?? networkId.Value;
        SmartPayCompanyOptions options = await _smartPaySettings.GetOrCreateOptionsAsync(companyNetworkId);
        ViewBag.CompanyNetworkId = companyNetworkId;
        return View(options);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Settings(
        string smartPayEnabled,
        SmartPayAllocationPolicy smartPayAllocationPolicy,
        int smartIntentTtlMinutes,
        OverdueRenewalPolicy overdueRenewalPolicy = OverdueRenewalPolicy.PayArrears,
        bool unifiedSubscriptionEndDayEnabled = false,
        int? unifiedSubscriptionEndDay = null,
        int? unifiedSubscriptionEndHour = null,
        int? unifiedSubscriptionEndMinute = null)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction("Login", "Account", new { area = "" });
        }

        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToAction("Index", "Network", new { area = "CompanyAdmin" });
        }

        Network? network = await _context.Networks.AsNoTracking().FirstOrDefaultAsync(n => n.Id == networkId.Value);
        int companyNetworkId = network?.ParentNetworkId ?? networkId.Value;
        bool enabled = string.Equals(smartPayEnabled?.Trim(), "true", StringComparison.OrdinalIgnoreCase);

        try
        {
            await _smartPaySettings.SaveOptionsAsync(
                companyNetworkId,
                enabled,
                smartPayAllocationPolicy,
                smartIntentTtlMinutes,
                overdueRenewalPolicy,
                user.Id,
                unifiedSubscriptionEndDayEnabled,
                unifiedSubscriptionEndDay,
                unifiedSubscriptionEndHour,
                unifiedSubscriptionEndMinute);

            TempData["Success"] = "تم حفظ الإعدادات بنجاح.";
        }
        catch (InvalidOperationException ex)
        {
            TempData["Error"] = ex.Message;
        }
        catch (Exception)
        {
            TempData["Error"] = "تعذر حفظ الإعدادات. حاول مرة أخرى.";
        }

        return RedirectToAction(nameof(Settings));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(int id, decimal? confirmedAmount = null, string? adminNotes = null)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction("Login", "Account", new { area = "" });
        }

        SmartPaySettlementResult result = await _settlement.ApproveAsync(
            id,
            user.Id,
            ClientWalletTopUpRecipientTarget.CompanyManager,
            null,
            confirmedAmount,
            adminNotes);

        TempData[result.Success ? "Success" : "Error"] = result.Success
            ? (result.CyclesApplied > 0
                ? $"تم الاعتماد. تجديد: {result.CyclesApplied} دورة مع مزامنة مايكروتيك ومجدّد هذا الشهر. متبقي محفظة: {result.AllocatedToWallet:N0}."
                : $"تم الاعتماد. إيداع محفظة: {result.AllocatedToWallet:N0} (بدون دورة تجديد).")
            : result.ErrorMessage ?? "تعذر الاعتماد.";

        return RedirectToAction(nameof(Index), new { status = ClientPaymentIntentStatus.AwaitingReview });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject(int id, string? adminNotes = null)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction("Login", "Account", new { area = "" });
        }

        SmartPaySettlementResult result = await _settlement.RejectAsync(
            id,
            user.Id,
            ClientWalletTopUpRecipientTarget.CompanyManager,
            null,
            adminNotes);

        TempData[result.Success ? "Success" : "Error"] = result.Success
            ? "تم رفض الطلب."
            : result.ErrorMessage ?? "تعذر الرفض.";

        return RedirectToAction(nameof(Index), new { status = ClientPaymentIntentStatus.AwaitingReview });
    }
}
