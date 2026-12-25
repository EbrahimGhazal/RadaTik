using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services.Clients;

namespace RadaTik.Controllers;

public partial class ClientsController
{
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "NetworkAdministrator,SystemAdministrator,CompanyEmployee,Employee,EmployeeLegacy")]
    [RequirePermission("Clients.ChangeSpeed")]
    public async Task<IActionResult> ScheduleTemporarySpeedJson(
        int temporaryProfileId,
        int[]? clientIds = null,
        int? durationHours = null,
        int? durationDays = null,
        string? endsAt = null,
        string? notes = null,
        bool replaceExisting = true)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            return Json(new { success = false, message = "يرجى تحديد شبكة أولاً" });
        }

        DateTime? parsedEnds = null;
        if (!string.IsNullOrWhiteSpace(endsAt)
            && DateTime.TryParse(endsAt, out DateTime endsParsed))
        {
            parsedEnds = endsParsed;
        }
        else if (durationHours is > 0)
        {
            parsedEnds = DateTime.Now.AddHours(durationHours.Value);
        }
        else if (durationDays is > 0)
        {
            parsedEnds = DateTime.Now.AddDays(durationDays.Value);
        }

        if (parsedEnds is null)
        {
            return Json(new { success = false, message = "حدد المدة (ساعات أو أيام) أو وقت الانتهاء." });
        }

        TemporarySpeedScheduleResult result = await _app.TemporarySpeed.ScheduleAsync(
            networkId.Value,
            clientIds ?? Array.Empty<int>(),
            temporaryProfileId,
            parsedEnds.Value,
            user?.Id,
            notes,
            replaceExisting);

        return Json(new
        {
            success = result.Success,
            message = result.Message,
            scheduledCount = result.ScheduledCount,
            errors = result.Errors
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "NetworkAdministrator,SystemAdministrator,CompanyEmployee,Employee,EmployeeLegacy")]
    [RequirePermission("Clients.ChangeSpeed")]
    public async Task<IActionResult> RevertTemporarySpeedJson(
        int[]? clientIds = null,
        bool cancel = true)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            return Json(new { success = false, message = "يرجى تحديد شبكة أولاً" });
        }

        TemporarySpeedScheduleResult result = await _app.TemporarySpeed.RevertNowAsync(
            networkId.Value,
            clientIds ?? Array.Empty<int>(),
            markCancelled: cancel);

        return Json(new
        {
            success = result.Success,
            message = result.Message,
            revertedCount = result.RevertedCount,
            failedCount = result.FailedCount,
            errors = result.Errors
        });
    }

    [HttpGet]
    [Authorize(Roles = "NetworkAdministrator,SystemAdministrator,CompanyEmployee,Employee,EmployeeLegacy,Employee")]
    [RequirePermission("Clients.View")]
    public async Task<IActionResult> ActiveTemporarySpeedJson()
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            return Json(new { success = false, items = Array.Empty<object>() });
        }

        IReadOnlyList<TemporarySpeedActiveItem> items =
            await _app.TemporarySpeed.GetActiveForNetworkAsync(networkId.Value);

        return Json(new
        {
            success = true,
            items = items.Select(i => new
            {
                clientId = i.ClientId,
                scheduleId = i.ScheduleId,
                temporaryProfileId = i.TemporaryProfileId,
                temporaryProfileName = i.TemporaryProfileName,
                endsAt = i.EndsAt.ToString("yyyy-MM-ddTHH:mm:ss"),
                endsAtDisplay = i.EndsAt.ToString("yyyy/MM/dd HH:mm")
            })
        });
    }
}
