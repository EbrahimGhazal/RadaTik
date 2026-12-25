using Microsoft.AspNetCore.Mvc;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Services.Company;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

public partial class CompanySettingsController
{
    [HttpGet]
    public async Task<IActionResult> Presence(
        string? tab,
        [FromServices] ICompanyClientPresenceService presence,
        CancellationToken ct)
    {
        (CompanyBusinessScopeHelper.CompanyScope? scope, IActionResult? redirect) =
            await ResolveHubScopeAsync(ct);
        if (redirect != null)
        {
            return redirect;
        }

        CompanyClientPresenceAdminPage? page = await presence.GetAdminPageAsync(scope!.CompanyNetworkId, tab, ct);
        if (page == null)
        {
            TempData["Error"] = "تعذر تحميل إعدادات التواصل.";
            return RedirectToAction(nameof(Index));
        }

        ViewData["Title"] = "التواصل والحضور العام";
        ViewBag.HubActiveSection = "presence";
        return View(page);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> PresenceAddSocial(
        SocialMediaPlatform platform,
        string? displayName,
        string? url,
        bool isVisibleToClients,
        [FromServices] ICompanyClientPresenceService presence,
        CancellationToken ct) =>
        RunPresenceAsync(
            presence,
            selected => presence.AddSocialAsync(selected, new CompanySocialLinkSaveCommand
            {
                Platform = platform,
                DisplayName = displayName,
                Url = url,
                IsVisibleToClients = isVisibleToClients
            }, ct),
            "social",
            ct);

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> PresenceToggleSocial(
        int id,
        [FromServices] ICompanyClientPresenceService presence,
        CancellationToken ct) =>
        RunPresenceAsync(presence, selected => presence.ToggleSocialAsync(selected, id, ct), "social", ct);

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> PresenceDeleteSocial(
        int id,
        [FromServices] ICompanyClientPresenceService presence,
        CancellationToken ct) =>
        RunPresenceAsync(presence, selected => presence.DeleteSocialAsync(selected, id, ct), "social", ct);

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> PresenceAddComplaint(
        string? label,
        string? phoneNumber,
        bool isVisibleToClients,
        [FromServices] ICompanyClientPresenceService presence,
        CancellationToken ct) =>
        RunPresenceAsync(
            presence,
            selected => presence.AddComplaintAsync(selected, new CompanyComplaintContactSaveCommand
            {
                Label = label,
                PhoneNumber = phoneNumber,
                IsVisibleToClients = isVisibleToClients
            }, ct),
            "complaints",
            ct);

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> PresenceToggleComplaint(
        int id,
        [FromServices] ICompanyClientPresenceService presence,
        CancellationToken ct) =>
        RunPresenceAsync(presence, selected => presence.ToggleComplaintAsync(selected, id, ct), "complaints", ct);

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> PresenceDeleteComplaint(
        int id,
        [FromServices] ICompanyClientPresenceService presence,
        CancellationToken ct) =>
        RunPresenceAsync(presence, selected => presence.DeleteComplaintAsync(selected, id, ct), "complaints", ct);

    private async Task<IActionResult> RunPresenceAsync(
        ICompanyClientPresenceService _,
        Func<int, Task<(bool Ok, string Message)>> action,
        string tab,
        CancellationToken ct)
    {
        (CompanyBusinessScopeHelper.CompanyScope? scope, IActionResult? redirect) =
            await ResolveHubScopeAsync(ct);
        if (redirect != null)
        {
            return redirect;
        }

        (bool ok, string message) = await action(scope!.CompanyNetworkId);
        TempData[ok ? "Success" : "Error"] = message;
        return RedirectToAction(nameof(Presence), new { tab });
    }
}
