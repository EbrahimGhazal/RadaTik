using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RadaTik.Areas.ClientPortal.ViewModels.Setup;
using RadaTik.Data;
using global::RadaTik.Models;
using global::RadaTik.Security;
using global::RadaTik.Services;
using global::RadaTik.Services.Clients;

namespace RadaTik.Areas.ClientPortal.Controllers;

[Area("ClientPortal")]
[Authorize(Roles = RoleNames.Client)]
public class SetupController(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    ApplicationDbContext db,
    IClientMembershipContractAcceptanceService contractAcceptance,
    ILogger<SetupController> logger) : Controller
{
    [HttpGet]
    public async Task<IActionResult> RequiredPassword()
    {
        ApplicationUser? user = await userManager.GetUserAsync(User);
        if (user == null)
        {
            return Challenge();
        }

        if (!user.MustChangePassword)
        {
            return RedirectAfterPassword();
        }

        ViewData["Title"] = "تعيين كلمة مرور البوابة";
        return View(new ClientPortalRequiredPasswordViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RequiredPassword(ClientPortalRequiredPasswordViewModel model)
    {
        ApplicationUser? user = await userManager.GetUserAsync(User);
        if (user == null)
        {
            return Challenge();
        }

        if (!user.MustChangePassword)
        {
            return RedirectAfterPassword();
        }

        if (!ModelState.IsValid)
        {
            ViewData["Title"] = "تعيين كلمة مرور البوابة";
            return View(model);
        }

        (bool success, IReadOnlyList<string> errors) = await ClientPortalAccountPasswordService.SetPortalPasswordAsync(
            userManager,
            user,
            model.NewPassword,
            completingRequiredChange: true);

        if (!success)
        {
            foreach (string error in errors)
            {
                ModelState.AddModelError(string.Empty, error);
            }

            ViewData["Title"] = "تعيين كلمة مرور البوابة";
            return View(model);
        }

        await signInManager.RefreshSignInAsync(user);
        logger.LogInformation(
            "Client portal user {UserId} changed portal password (MikroTik PPPoE password unchanged).",
            user.Id);

        TempData["Success"] = "تم تعيين كلمة مرور البوابة. لم يتم تغيير كلمة مرور الإنترنت (PPPoE) على المايكروتك.";
        return RedirectAfterPassword();
    }

    [HttpGet]
    public async Task<IActionResult> MembershipContract(CancellationToken ct)
    {
        ApplicationUser? user = await userManager.GetUserAsync(User);
        if (user == null)
        {
            return Challenge();
        }

        if (user.MustChangePassword)
        {
            return RedirectToRoute("clientPortal-setup-requiredPassword");
        }

        Client? client = await LoadClientAsync(user, ct);
        if (client == null)
        {
            TempData["Error"] = "تعذر العثور على ملف المشترك.";
            return RedirectToRoute("clientPortal-dashboard");
        }

        if (await contractAcceptance.HasAcceptedAsync(client.Id, ct))
        {
            return RedirectToRoute("clientPortal-dashboard");
        }

        ClientContractPrintViewData? preview = await contractAcceptance.BuildUnsignedPreviewAsync(client, ct);
        if (preview == null)
        {
            TempData["Error"] = "تعذر تحميل عقد الانضمام. تواصل مع الشركة.";
            return RedirectToRoute("clientPortal-dashboard");
        }

        ViewData["Title"] = "توقيع عقد الانضمام";
        return View(new ClientPortalMembershipContractSignViewModel
        {
            ContractTitle = preview.ContractTitle,
            RecordNumber = preview.RecordNumber,
            LicenseNumber = preview.LicenseNumber,
            BodyHtml = preview.BodyHtml,
            NetworkName = client.Network?.Name ?? string.Empty,
            SubscriberName = client.Name ?? string.Empty,
            SubscriberNumber = client.SID ?? string.Empty,
            ContractDate = preview.ContractDate,
            SignerFullName = client.Name ?? string.Empty
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MembershipContract(
        ClientPortalMembershipContractSignViewModel model,
        CancellationToken ct)
    {
        ApplicationUser? user = await userManager.GetUserAsync(User);
        if (user == null)
        {
            return Challenge();
        }

        if (user.MustChangePassword)
        {
            return RedirectToRoute("clientPortal-setup-requiredPassword");
        }

        Client? client = await LoadClientAsync(user, ct);
        if (client == null)
        {
            TempData["Error"] = "تعذر العثور على ملف المشترك.";
            return RedirectToRoute("clientPortal-dashboard");
        }

        if (await contractAcceptance.HasAcceptedAsync(client.Id, ct))
        {
            return RedirectToRoute("clientPortal-dashboard");
        }

        ClientContractPrintViewData? preview = await contractAcceptance.BuildUnsignedPreviewAsync(client, ct);
        if (preview == null)
        {
            TempData["Error"] = "تعذر تحميل عقد الانضمام.";
            return RedirectToRoute("clientPortal-dashboard");
        }

        model.ContractTitle = preview.ContractTitle;
        model.RecordNumber = preview.RecordNumber;
        model.LicenseNumber = preview.LicenseNumber;
        model.BodyHtml = preview.BodyHtml;
        model.NetworkName = client.Network?.Name ?? string.Empty;
        model.SubscriberName = client.Name ?? string.Empty;
        model.SubscriberNumber = client.SID ?? string.Empty;
        model.ContractDate = preview.ContractDate;

        if (!ModelState.IsValid)
        {
            ViewData["Title"] = "توقيع عقد الانضمام";
            return View(model);
        }

        string? ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        string? ua = Request.Headers.UserAgent.ToString();
        (bool ok, string? error, _) = await contractAcceptance.AcceptAsync(
            client,
            user,
            model.SignerFullName,
            model.SignatureDataUrl,
            ip,
            ua,
            ct);

        if (!ok)
        {
            ModelState.AddModelError(string.Empty, error ?? "تعذر حفظ التوقيع.");
            ViewData["Title"] = "توقيع عقد الانضمام";
            return View(model);
        }

        logger.LogInformation("Client {ClientId} signed membership contract.", client.Id);
        TempData["Success"] = "تم توقيع عقد الانضمام بنجاح. يمكنك مراجعة العقد أو طباعته من قائمة حسابي.";
        return RedirectToRoute("clientPortal-dashboard");
    }

    private async Task<Client?> LoadClientAsync(ApplicationUser user, CancellationToken ct)
    {
        if (user.ClientId is not int clientId)
        {
            return null;
        }

        return await db.Clients.AsNoTracking()
            .Include(c => c.Network)
            .Include(c => c.Profile)
            .FirstOrDefaultAsync(c => c.Id == clientId, ct);
    }

    private IActionResult RedirectAfterPassword()
    {
        // Middleware will send unsigned clients to the contract step.
        return RedirectToRoute("clientPortal-setup-membershipContract");
    }
}
