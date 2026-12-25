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
    [HttpGet]
    public async Task<IActionResult> AiDesk(int? agentId, CancellationToken ct)
    {
        if (!await CanManageSettingsAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            TempData["Error"] = "لا توجد شبكة مرتبطة بحسابك.";
            return RedirectToAction("Index", "Dashboard");
        }

        CustomerServiceAiTeamSnapshot team = await _aiTeam.GetTeamSnapshotAsync(networkId.Value, ct);
        List<NetworkCustomerServiceAiAgent> agents = team.Agents
            .Where(a => a.Role != CustomerServiceAiAgentRole.InternalCopilot)
            .OrderBy(a => a.SortOrder)
            .ThenBy(a => a.Id)
            .ToList();

        IReadOnlyList<CustomerServiceAiDeskThreadListItem> threads =
            await _aiDesk.ListThreadsAsync(networkId.Value, ct);

        ViewData["Title"] = "مكتب المدير";
        ViewData["BodyClass"] = "cs-settings-page";
        ViewBag.Agents = agents;
        ViewBag.PreselectAgentId = agentId;
        ViewBag.Threads = threads;
        return View("~/Views/CustomerService/AiDesk.cshtml");
    }

    [HttpGet]
    public async Task<IActionResult> AiDeskThread(int id, CancellationToken ct)
    {
        if (!await CanManageSettingsAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            TempData["Error"] = "لا توجد شبكة مرتبطة بحسابك.";
            return RedirectToAction("Index", "Dashboard");
        }

        CustomerServiceAiDeskThreadDetail? thread = await _aiDesk.GetThreadAsync(networkId.Value, id, ct);
        if (thread == null)
        {
            TempData["Error"] = "محادثة المكتب غير موجودة.";
            return RedirectToAction(nameof(AiDesk));
        }

        CustomerServiceAiTeamSnapshot team = await _aiTeam.GetTeamSnapshotAsync(networkId.Value, ct);
        List<NetworkCustomerServiceAiAgent> agents = team.Agents
            .Where(a => a.Role != CustomerServiceAiAgentRole.InternalCopilot)
            .OrderBy(a => a.SortOrder)
            .ThenBy(a => a.Id)
            .ToList();

        ViewData["Title"] = thread.Subject ?? $"مكتب المدير #{id}";
        ViewData["BodyClass"] = "cs-settings-page";
        ViewBag.Agents = agents;
        return View("~/Views/CustomerService/AiDeskThread.cshtml", thread);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AiDeskStart(
        int[]? agentIds,
        CustomerServiceDeskProcessMode mode,
        string? subject,
        string body,
        CancellationToken ct)
    {
        if (!await CanManageSettingsAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            TempData["Error"] = "لا توجد شبكة.";
            return RedirectToAction(nameof(AiDesk));
        }

        CustomerServiceActionResult result = await _aiDesk.StartThreadAsync(
            networkId.Value,
            user.Id,
            agentIds ?? [],
            mode,
            subject,
            body ?? "",
            ct);

        TempData[result.Ok ? "Success" : "Error"] = result.Message;
        if (result.Ok && result.ConversationId.HasValue)
        {
            return RedirectToAction(nameof(AiDeskThread), new { id = result.ConversationId.Value });
        }

        return RedirectToAction(nameof(AiDesk));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AiDeskSend(
        int id,
        int[]? agentIds,
        CustomerServiceDeskProcessMode? mode,
        string body,
        CancellationToken ct)
    {
        if (!await CanManageSettingsAsync())
        {
            return Forbid();
        }

        ApplicationUser user = (await _userManager.GetUserAsync(User))!;
        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _db, user);
        if (!networkId.HasValue)
        {
            return RedirectToAction(nameof(AiDesk));
        }

        CustomerServiceActionResult result = await _aiDesk.SendAsync(
            networkId.Value,
            id,
            user.Id,
            body ?? "",
            agentIds,
            mode,
            ct);

        TempData[result.Ok ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(AiDeskThread), new { id });
    }
}
