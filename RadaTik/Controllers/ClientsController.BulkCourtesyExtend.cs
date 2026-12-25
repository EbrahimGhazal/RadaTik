using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services.Clients;

namespace RadaTik.Controllers;

public partial class ClientsController
{
    /// <summary>
    /// تفعيل + تمديد مجاملاتي (3 أو 5 أيام) — مرة واحدة فقط لكل مشترك في الشهر.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "NetworkAdministrator,SystemAdministrator,CompanyEmployee,Employee,EmployeeLegacy")]
    [RequirePermission("Clients.CourtesyExtend")]
    public async Task<IActionResult> BulkActivateCourtesyExtendJson(
        int days,
        int[]? clientIds = null)
    {
        if (days is not (3 or 5))
        {
            return Json(new { success = false, message = "اختر تمديد 3 أو 5 أيام فقط." });
        }

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            return Json(new { success = false, status = "NetworkRequired", message = "يرجى تحديد شبكة أولاً" });
        }

        try
        {
            BulkRenewClientsResult result = await _app.Lifecycle.BulkActivateAndCourtesyExtendAsync(
                networkId.Value,
                clientIds,
                days);

            return Json(new
            {
                success = result.Success,
                status = result.Success
                    ? (result.FailedCount > 0 ? "PartialSuccess" : "Success")
                    : "Failed",
                message = result.Message,
                requestedCount = result.RequestedCount,
                succeededCount = result.SucceededCount,
                failedCount = result.FailedCount,
                notFoundCount = result.NotFoundCount,
                errors = result.Errors,
                days
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "خطأ في التفعيل والتمديد المجاملاتي ({Days} أيام)", days);
            return Json(new
            {
                success = false,
                status = "Error",
                message = "تعذر تنفيذ التفعيل والتمديد. حاول مرة أخرى."
            });
        }
    }
}
