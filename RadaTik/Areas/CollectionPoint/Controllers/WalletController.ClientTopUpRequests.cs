using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using global::RadaTik.Data;
using global::RadaTik.Helpers;
using global::RadaTik.Models;
using global::RadaTik.Security;
using global::RadaTik.Services;

namespace RadaTik.Areas.CollectionPoint.Controllers;

public partial class WalletController
{

    /// <summary>طلبات تغذية المشتركين الموجّهة لنقطة التحصيل.</summary>
    [HttpGet]
    public async Task<IActionResult> ClientTopUpRequests(ClientWalletTopUpRequestStatus? status = null)
    {
        ViewData["Title"] = "طلبات تغذية رصيد للمشتركين";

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

        IQueryable<ClientWalletTopUpRequest> query = _context.ClientWalletTopUpRequests
            .AsNoTracking()
            .Include(r => r.Client)
            .Include(r => r.PaymentMethod)
            .Where(r =>
                r.RecipientTarget == ClientWalletTopUpRecipientTarget.CollectionPoint &&
                r.TargetCollectionPointAccountId == account.Id);

        if (status.HasValue)
        {
            query = query.Where(r => r.Status == status.Value);
        }

        List<ClientWalletTopUpRequest> items = await query
            .OrderByDescending(r => r.RequestedAt)
            .Take(200)
            .ToListAsync();

        ViewBag.SelectedStatus = status;
        ViewBag.PendingCount = await _context.ClientWalletTopUpRequests.CountAsync(r =>
            r.TargetCollectionPointAccountId == account.Id &&
            r.RecipientTarget == ClientWalletTopUpRecipientTarget.CollectionPoint &&
            r.Status == ClientWalletTopUpRequestStatus.Pending);
        ViewBag.AccountBalance = account.Balance;

        return View("ClientTopUpRequests", items);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ApproveClientTopUp(int id, string? adminNotes = null)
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
            return RedirectToAction(nameof(ClientTopUpRequests));
        }

        ClientWalletTopUpApprovalResult result = await _clientTopUpApprovalService.ApproveAsync(
            id,
            user.Id,
            ClientWalletTopUpRecipientTarget.CollectionPoint,
            account.Id,
            adminNotes);

        TempData[result.Success ? "Success" : "Error"] = result.Success
            ? "تمت الموافقة وإضافة الرصيد لمحفظة المشترك."
            : result.ErrorMessage ?? "تعذر الموافقة.";

        return RedirectToAction(nameof(ClientTopUpRequests));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RejectClientTopUp(int id, string? adminNotes = null)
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
            return RedirectToAction(nameof(ClientTopUpRequests));
        }

        ClientWalletTopUpApprovalResult result = await _clientTopUpApprovalService.RejectAsync(
            id,
            user.Id,
            ClientWalletTopUpRecipientTarget.CollectionPoint,
            account.Id,
            adminNotes);

        TempData[result.Success ? "Success" : "Error"] = result.Success
            ? "تم رفض الطلب."
            : result.ErrorMessage ?? "تعذر رفض الطلب.";

        return RedirectToAction(nameof(ClientTopUpRequests));
    }
}
