using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services.Clients;

namespace RadaTik.Controllers;

public partial class ClientsController
{
    private sealed class ClientServerSelectionDto
    {
        public int ClientId { get; set; }
        public int[]? ServerIds { get; set; }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "NetworkAdministrator,SystemAdministrator,CompanyEmployee,Employee,EmployeeLegacy")]
    public async Task<IActionResult> BulkFreezeSelectedJson(
        int[]? clientIds = null,
        int[]? serverIds = null,
        string? selectionJson = null)
    {
        if (User.IsInRole(RoleNames.CompanyEmployee) || User.IsInRole(RoleNames.EmployeeLegacy))
        {
            bool canFreeze = await _app.Permission.HasPermissionAsync(User, "Clients.Freeze");
            if (!canFreeze)
            {
                return Forbid();
            }
        }

        return await RunBulkFreezeOrUnfreezeAsync(clientIds, freeze: true, serverIds, selectionJson);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "NetworkAdministrator,SystemAdministrator,CompanyEmployee,Employee,EmployeeLegacy")]
    public async Task<IActionResult> BulkUnfreezeSelectedJson(
        int[]? clientIds = null,
        int[]? serverIds = null,
        string? selectionJson = null)
    {
        if (User.IsInRole(RoleNames.CompanyEmployee) || User.IsInRole(RoleNames.EmployeeLegacy))
        {
            bool canFreeze = await _app.Permission.HasPermissionAsync(User, "Clients.Freeze");
            if (!canFreeze)
            {
                return Forbid();
            }
        }

        return await RunBulkFreezeOrUnfreezeAsync(clientIds, freeze: false, serverIds, selectionJson);
    }

    private static IReadOnlyDictionary<int, IReadOnlyList<int>>? ParsePerClientServerSelection(string? selectionJson)
    {
        if (string.IsNullOrWhiteSpace(selectionJson))
        {
            return null;
        }

        try
        {
            List<ClientServerSelectionDto>? rows = JsonSerializer.Deserialize<List<ClientServerSelectionDto>>(
                selectionJson,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (rows == null || rows.Count == 0)
            {
                return null;
            }

            Dictionary<int, IReadOnlyList<int>> map = new();
            foreach (ClientServerSelectionDto row in rows)
            {
                if (row.ClientId <= 0 || row.ServerIds == null || row.ServerIds.Length == 0)
                {
                    continue;
                }

                int[] ids = row.ServerIds.Where(id => id > 0).Distinct().ToArray();
                if (ids.Length == 0)
                {
                    continue;
                }

                map[row.ClientId] = ids;
            }

            return map.Count == 0 ? null : map;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private async Task<IActionResult> RunBulkFreezeOrUnfreezeAsync(
        int[]? clientIds,
        bool freeze,
        int[]? serverIds,
        string? selectionJson)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!networkId.HasValue)
        {
            return Json(new { success = false, status = "NetworkRequired", message = "يرجى تحديد شبكة أولاً" });
        }

        string actionAr = freeze ? "تجميد" : "تفعيل";
        try
        {
            IReadOnlyDictionary<int, IReadOnlyList<int>>? perClient = ParsePerClientServerSelection(selectionJson);
            BulkFreezeClientsResult result = await _app.Lifecycle.BulkFreezeOrUnfreezeAsync(
                networkId.Value,
                clientIds,
                freeze,
                serverIds,
                perClient);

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
                freeze,
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "خطأ في {Action} المشتركين المحددين", actionAr);
            return Json(new
            {
                success = false,
                status = "Error",
                message = $"تعذر {actionAr} المشتركين المحددين. حاول مرة أخرى.",
            });
        }
    }
}
