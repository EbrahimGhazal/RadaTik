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
    /// تجديد اشتراك المشتركين المحددين لمدة شهر من تاريخ الانتهاء الحالي (مثل زر التجديد الفردي).
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "NetworkAdministrator,SystemAdministrator,CompanyEmployee,Employee,EmployeeLegacy")]
    public async Task<IActionResult> BulkRenewSelectedJson(int[]? clientIds = null)
    {
        if (User.IsInRole(RoleNames.CompanyEmployee) || User.IsInRole(RoleNames.EmployeeLegacy))
        {
            bool canRenew = await _app.Permission.HasPermissionAsync(User, "Clients.Renew");
            if (!canRenew)
            {
                return Forbid();
            }
        }

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            return Json(new { success = false, status = "NetworkRequired", message = "يرجى تحديد شبكة أولاً" });
        }

        try
        {
            BulkRenewClientsResult result = await _app.Lifecycle.BulkRenewOneMonthAsync(
                networkId.Value,
                clientIds);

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
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "خطأ في تجديد اشتراك المشتركين المحددين");
            return Json(new
            {
                success = false,
                status = "Error",
                message = "تعذر تجديد اشتراك المشتركين المحددين. حاول مرة أخرى.",
            });
        }
    }
}
