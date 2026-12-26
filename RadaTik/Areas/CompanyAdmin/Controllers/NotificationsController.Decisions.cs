using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using global::RadaTik.Data;
using global::RadaTik.Helpers;
using global::RadaTik.Models;
using global::RadaTik.Security;
using global::RadaTik.Services.Notifications;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

public partial class NotificationsController
{
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AcceptRequest(int id, string? notes = null, string? returnUrl = null)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction("Login", "Account", new { area = "" });
        }

        UserNotification? row = await _inbox.GetOwnedAsync(user.Id, id);
        if (row == null)
        {
            return NotFound();
        }

        ApplyDecisionTempData(await _requestDecision.AcceptAsync(row, user, User, notes));
        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl);
        }

        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RejectRequest(int id, string? notes = null, string? returnUrl = null)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction("Login", "Account", new { area = "" });
        }

        UserNotification? row = await _inbox.GetOwnedAsync(user.Id, id);
        if (row == null)
        {
            return NotFound();
        }

        ApplyDecisionTempData(await _requestDecision.RejectAsync(row, user, User, notes));
        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl);
        }

        return RedirectToAction(nameof(Details), new { id });
    }

    private void ApplyDecisionTempData(NotificationRequestDecisionResult result)
    {
        if (!string.IsNullOrWhiteSpace(result.InfoMessage))
        {
            TempData["Info"] = result.InfoMessage;
        }

        if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
        {
            TempData["Error"] = result.ErrorMessage;
        }

        if (!string.IsNullOrWhiteSpace(result.SuccessMessage))
        {
            TempData["Success"] = result.SuccessMessage;
        }
    }

}
