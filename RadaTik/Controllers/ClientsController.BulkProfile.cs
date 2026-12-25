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
    /// تغيير بروفايل (سرعة) المشتركين المحددين — يشترط نفس السيرفر الأساسي.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "NetworkAdministrator,SystemAdministrator,CompanyEmployee,Employee,EmployeeLegacy")]
    [RequirePermission("Clients.ChangeSpeed")]
    public async Task<IActionResult> BulkChangeProfileJson(
        int profileId,
        int[]? clientIds = null,
        string? selectionJson = null)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

        if (!networkId.HasValue)
        {
            return Json(new { success = false, status = "NetworkRequired", message = "يرجى تحديد شبكة أولاً" });
        }

        if (profileId <= 0)
        {
            return Json(new { success = false, status = "InvalidProfile", message = "الرجاء اختيار بروفايل" });
        }

        try
        {
            IReadOnlyDictionary<int, IReadOnlyList<int>>? perClient = ParsePerClientServerSelection(selectionJson);
            BulkChangeProfileResult result = await _app.Lifecycle.BulkChangeProfileAsync(
                networkId.Value,
                clientIds,
                profileId,
                perClient);

            if (result.Success && clientIds is { Length: > 0 })
            {
                // تغيير بروفايل يدوي يلغي أي سرعة مؤقتة/دورية نشطة لهؤلاء المشتركين.
                await _app.TemporarySpeed.CancelActiveForClientsAsync(
                    networkId.Value,
                    clientIds,
                    "أُلغي بسبب تغيير بروفايل يدوي");
                await _app.RecurringSpeed.CancelActiveForClientsAsync(
                    networkId.Value,
                    clientIds,
                    "أُلغي بسبب تغيير بروفايل يدوي");
            }

            return Json(new
            {
                success = result.Success,
                status = result.Success
                    ? (result.SyncFailedCount > 0 ? "PartialSuccess" : "Success")
                    : "Failed",
                updatedCount = result.UpdatedCount,
                requestedCount = result.RequestedCount,
                syncedCount = result.SyncedCount,
                syncFailedCount = result.SyncFailedCount,
                serverId = result.ServerId,
                profileName = result.ProfileName,
                message = result.Message,
                errors = result.Errors
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "خطأ في التغيير الجماعي للبروفايل");
            return Json(new
            {
                success = false,
                status = "Error",
                message = BuildFriendlyMikroTikErrorMessage("خطأ في تغيير البروفايل", ex)
            });
        }
    }
}
