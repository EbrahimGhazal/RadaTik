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
    public async Task<IActionResult> ScheduleRecurringSpeedJson(
        int scheduledProfileId,
        int[]? clientIds = null,
        int[]? daysOfWeek = null,
        string? windowStart = null,
        string? windowEnd = null,
        string? validFrom = null,
        string? validTo = null,
        string? notes = null,
        bool replaceExisting = true)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            return Json(new { success = false, message = "يرجى تحديد شبكة أولاً" });
        }

        int mask = 0;
        foreach (int day in daysOfWeek ?? Array.Empty<int>())
        {
            if (day is >= 0 and <= 6)
            {
                mask |= 1 << day;
            }
        }

        if (!TimeSpan.TryParse(windowStart, out TimeSpan startTs))
        {
            return Json(new { success = false, message = "وقت البداية غير صالح." });
        }

        if (!TimeSpan.TryParse(windowEnd, out TimeSpan endTs))
        {
            return Json(new { success = false, message = "وقت النهاية غير صالح." });
        }

        if (!DateTime.TryParse(validFrom, out DateTime fromDt))
        {
            fromDt = DateTime.Today;
        }

        if (!DateTime.TryParse(validTo, out DateTime toDt))
        {
            return Json(new { success = false, message = "حدد تاريخ نهاية صلاحية الجدولة." });
        }

        RecurringSpeedScheduleResult result = await _app.RecurringSpeed.ScheduleAsync(
            networkId.Value,
            clientIds ?? Array.Empty<int>(),
            scheduledProfileId,
            mask,
            startTs,
            endTs,
            fromDt,
            toDt,
            user?.Id,
            notes,
            replaceExisting);

        return Json(new
        {
            success = result.Success,
            message = result.Message,
            scheduledCount = result.ScheduledCount,
            appliedCount = result.AppliedCount,
            errors = result.Errors
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "NetworkAdministrator,SystemAdministrator,CompanyEmployee,Employee,EmployeeLegacy")]
    [RequirePermission("Clients.ChangeSpeed")]
    public async Task<IActionResult> CancelRecurringSpeedJson(int[]? clientIds = null)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            return Json(new { success = false, message = "يرجى تحديد شبكة أولاً" });
        }

        RecurringSpeedScheduleResult result = await _app.RecurringSpeed.CancelAsync(
            networkId.Value,
            clientIds ?? Array.Empty<int>(),
            revertIfApplied: true);

        return Json(new
        {
            success = result.Success,
            message = result.Message,
            cancelledCount = result.CancelledCount,
            revertedCount = result.RevertedCount,
            errors = result.Errors
        });
    }

    [HttpGet]
    [Authorize(Roles = "NetworkAdministrator,SystemAdministrator,CompanyEmployee,Employee,EmployeeLegacy,Employee")]
    [RequirePermission("Clients.View")]
    public async Task<IActionResult> ActiveRecurringSpeedJson()
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            return Json(new { success = false, items = Array.Empty<object>() });
        }

        IReadOnlyList<RecurringSpeedActiveItem> items =
            await _app.RecurringSpeed.GetActiveForNetworkAsync(networkId.Value);

        return Json(new
        {
            success = true,
            items = items.Select(i => new
            {
                clientId = i.ClientId,
                scheduleId = i.ScheduleId,
                scheduledProfileId = i.ScheduledProfileId,
                scheduledProfileName = i.ScheduledProfileName,
                daysOfWeekMask = i.DaysOfWeekMask,
                daysDisplay = i.DaysDisplay,
                windowStart = i.WindowStart.ToString(@"hh\:mm"),
                windowEnd = i.WindowEnd.ToString(@"hh\:mm"),
                windowDisplay = i.WindowDisplay,
                validFrom = i.ValidFrom.ToString("yyyy-MM-dd"),
                validTo = i.ValidTo.ToString("yyyy-MM-dd"),
                validToDisplay = i.ValidTo.ToString("yyyy/MM/dd"),
                isCurrentlyApplied = i.IsCurrentlyApplied
            })
        });
    }
}
