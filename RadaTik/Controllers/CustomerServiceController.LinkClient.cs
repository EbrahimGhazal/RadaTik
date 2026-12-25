using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services;
using RadaTik.Services.CustomerService;
using RadaTik.ViewModels.CustomerService;

namespace RadaTik.Controllers;

public partial class CustomerServiceController
{

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> LinkClient(int id, int clientId, CancellationToken ct)
    {
        if (!await CanUseAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            return RedirectToAction(nameof(Index));
        }

        CustomerServiceActionResult result = await _assistant.LinkClientAsync(
            networkId.Value, id, clientId, user.Id, ct);
        TempData[result.Ok ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(Conversation), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateTicket(int id, string? note, CancellationToken ct)
    {
        if (!await CanUseAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            return RedirectToAction(nameof(Index));
        }

        CustomerServiceActionResult result = await _assistant.CreateMaintenanceTicketAsync(
            networkId.Value, id, user.Id, note, ct);
        TempData[result.Ok ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(Conversation), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateSpeedChange(int id, int requestedProfileId, string? reason, CancellationToken ct)
    {
        if (!await CanUseAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            return RedirectToAction(nameof(Index));
        }

        CustomerServiceActionResult result = await _assistant.CreateSpeedChangeTicketAsync(
            networkId.Value, id, user.Id, requestedProfileId, reason, ct);
        TempData[result.Ok ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(Conversation), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Handoff(int id, string? note, CancellationToken ct)
    {
        if (!await CanUseAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            return RedirectToAction(nameof(Index));
        }

        CustomerServiceActionResult result = await _assistant.HandoffToHumanAsync(
            networkId.Value, id, user.Id, note, ct);
        TempData[result.Ok ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(Conversation), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Resume(int id, CancellationToken ct)
    {
        if (!await CanUseAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            return RedirectToAction(nameof(Index));
        }

        CustomerServiceActionResult result = await _assistant.ResumeAssistantAsync(
            networkId.Value, id, user.Id, ct);
        TempData[result.Ok ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(Conversation), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Close(int id, CancellationToken ct)
    {
        if (!await CanUseAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            return RedirectToAction(nameof(Index));
        }

        CustomerServiceActionResult result = await _assistant.CloseConversationAsync(
            networkId.Value, id, user.Id, ct);
        TempData[result.Ok ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(Index), new { status = "closed" });
    }

    protected virtual async Task<bool> CanUseAsync()
    {
        bool canClients = await _permissionService.HasPermissionAsync(User, "Clients.View");
        bool canRequests = await _permissionService.HasPermissionAsync(User, "Requests.View");
        return canClients && canRequests;
    }

    protected virtual Task<bool> CanManageSettingsAsync()
    {
        // مدير الشبكة / النظام فقط — يُعاد تعريفها في غلاف الموظف إن لزم.
        bool isAdmin = User.IsInRole(RoleNames.NetworkAdministrator)
                       || User.IsInRole(RoleNames.SystemAdministrator);
        return Task.FromResult(isAdmin);
    }
}
