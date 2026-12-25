using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RadaTik.Models;
using RadaTik.Services.Payments;

namespace RadaTik.Areas.CollectionPoint.Controllers;

public partial class WalletController
{
    [HttpGet]
    public async Task<IActionResult> SmartPayIntents(
        ClientPaymentIntentStatus? status = null,
        [FromServices] ICollectionCommissionEstimateService? commissionEstimate = null)
    {
        ViewData["Title"] = "شام كاش الذكي — طلبات المشتركين";

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction("Login", "Account", new { area = "" });
        }

        CollectionPointAccount? account = await _context.CollectionPointAccounts
            .FirstOrDefaultAsync(a => a.UserId == user.Id);
        if (account == null)
        {
            TempData["Error"] = "حساب نقطة التحصيل غير موجود.";
            return RedirectToAction(nameof(TopUp));
        }

        IQueryable<ClientPaymentIntent> query = _context.ClientPaymentIntents
            .AsNoTracking()
            .Include(i => i.Client)
            .Where(i =>
                i.RecipientTarget == ClientWalletTopUpRecipientTarget.CollectionPoint &&
                i.TargetCollectionPointAccountId == account.Id);

        if (status.HasValue)
        {
            query = query.Where(i => i.Status == status.Value);
        }

        List<ClientPaymentIntent> items = await query
            .OrderByDescending(i => i.CreatedAt)
            .Take(200)
            .ToListAsync();

        ViewBag.SelectedStatus = status;
        ViewBag.PendingCount = await _context.ClientPaymentIntents.CountAsync(i =>
            i.TargetCollectionPointAccountId == account.Id &&
            i.RecipientTarget == ClientWalletTopUpRecipientTarget.CollectionPoint &&
            i.Status == ClientPaymentIntentStatus.AwaitingReview);
        ViewBag.AmountToleranceSyp = SmartPayAmountRules.MatchToleranceSyp;
        if (commissionEstimate != null)
        {
            CollectionCommissionEstimate commissionBase = await commissionEstimate.EstimateAsync(0m);
            ViewBag.CommissionPercent = commissionBase.Percent;
            ViewBag.CommissionHasPricing = commissionBase.HasPricing;
        }

        return View("SmartPayIntents", items);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ApproveSmartPay(
        int id,
        decimal? confirmedAmount,
        string? adminNotes,
        [FromServices] IPaymentSettlementService settlement)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction("Login", "Account", new { area = "" });
        }

        CollectionPointAccount? account = await _context.CollectionPointAccounts
            .FirstOrDefaultAsync(a => a.UserId == user.Id);
        if (account == null)
        {
            TempData["Error"] = "حساب نقطة التحصيل غير موجود.";
            return RedirectToAction(nameof(SmartPayIntents));
        }

        SmartPaySettlementResult result = await settlement.ApproveAsync(
            id,
            user.Id,
            ClientWalletTopUpRecipientTarget.CollectionPoint,
            account.Id,
            confirmedAmount,
            adminNotes);

        TempData[result.Success ? "Success" : "Error"] = result.Success
            ? (result.CyclesApplied > 0
                ? $"تم الاعتماد. تجديد: {result.CyclesApplied} دورة مع مزامنة مايكروتيك ومجدّد هذا الشهر. متبقي: {result.AllocatedToWallet:N0}."
                : $"تم الاعتماد. إيداع محفظة: {result.AllocatedToWallet:N0} (بدون دورة تجديد).")
            : result.ErrorMessage ?? "تعذر الاعتماد.";

        return RedirectToAction(nameof(SmartPayIntents), new { status = ClientPaymentIntentStatus.AwaitingReview });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RejectSmartPay(
        int id,
        string? adminNotes,
        [FromServices] IPaymentSettlementService settlement)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction("Login", "Account", new { area = "" });
        }

        CollectionPointAccount? account = await _context.CollectionPointAccounts
            .FirstOrDefaultAsync(a => a.UserId == user.Id);
        if (account == null)
        {
            TempData["Error"] = "حساب نقطة التحصيل غير موجود.";
            return RedirectToAction(nameof(SmartPayIntents));
        }

        SmartPaySettlementResult result = await settlement.RejectAsync(
            id,
            user.Id,
            ClientWalletTopUpRecipientTarget.CollectionPoint,
            account.Id,
            adminNotes);

        TempData[result.Success ? "Success" : "Error"] = result.Success
            ? "تم رفض الطلب."
            : result.ErrorMessage ?? "تعذر الرفض.";

        return RedirectToAction(nameof(SmartPayIntents), new { status = ClientPaymentIntentStatus.AwaitingReview });
    }
}
