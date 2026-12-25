using Microsoft.AspNetCore.Mvc;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Services.Clients;

namespace RadaTik.Controllers;

public partial class ClientsController
{
    /// <summary>
    /// لقطة صفوف المشتركين لتحديث الجدول دون إعادة تحميل الصفحة بعد الإجراءات الجماعية.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> ClientsRowSnapshotJson(int[]? clientIds = null)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return Unauthorized();
        }

        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            return BadRequest(new { success = false, message = "يرجى تحديد شبكة أولاً" });
        }

        try
        {
            IReadOnlyList<ClientRowSnapshotItem> rows = await _app.RowSnapshot.GetRowsAsync(
                networkId.Value,
                clientIds ?? []);
            return Json(new
            {
                success = true,
                rows = rows.Select(r => new
                {
                    id = r.Id,
                    isActive = r.IsActive,
                    isPending = r.IsPending,
                    connectionStatus = r.ConnectionStatus,
                    profileName = r.ProfileName,
                    expirationDisplay = r.ExpirationDisplay,
                    lastRenewalDisplay = r.LastRenewalDisplay,
                    remainingText = r.RemainingText,
                    remainingTitle = r.RemainingTitle,
                    remainingTone = r.RemainingTone,
                    remainingUsesClock = r.RemainingUsesClock
                })
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "فشل جلب لقطة صفوف المشتركين للشبكة {NetworkId}", networkId);
            return StatusCode(500, new { success = false, message = "تعذر جلب بيانات الصفوف" });
        }
    }
}
