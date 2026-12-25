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
    /// مزامنة المحدد من قاعدة البيانات إلى MikroTik (إنشاء/تحديث الحساب والبروفايل وحالة التفعيل).
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "NetworkAdministrator,SystemAdministrator,CompanyEmployee,Employee")]
    public async Task<IActionResult> BulkSyncWithMikroTikJson(int[]? clientIds = null)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            return Json(new { success = false, status = "NetworkRequired", message = "يرجى تحديد شبكة أولاً" });
        }

        if (User.IsInRole(RoleNames.CompanyEmployee) || User.IsInRole(RoleNames.EmployeeLegacy))
        {
            bool canSync = await _app.Permission.HasPermissionAsync(User, "Clients.SyncMikroTik");
            if (!canSync)
            {
                return Json(new { success = false, status = "Forbidden", message = "لا تملك صلاحية مزامنة حساب مشترك." });
            }
        }

        try
        {
            BulkFreezeClientsResult result = await _app.Lifecycle.BulkSyncWithMikroTikAsync(
                networkId.Value,
                clientIds);

            return Json(new
            {
                success = result.Success,
                status = result.Success
                    ? (result.FailedCount > 0 || result.NotFoundCount > 0 ? "PartialSuccess" : "Success")
                    : "Failed",
                message = result.Message,
                requestedCount = result.RequestedCount,
                succeededCount = result.SucceededCount,
                failedCount = result.FailedCount,
                notFoundCount = result.NotFoundCount,
                errors = result.Errors
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "خطأ في المزامنة الجماعية مع MikroTik");
            return Json(new
            {
                success = false,
                status = "Error",
                message = "تعذر إكمال المزامنة مع MikroTik. تحقق من اتصال السيرفر ثم أعد المحاولة."
            });
        }
    }
}
