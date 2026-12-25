using Microsoft.AspNetCore.Mvc;
using RadaTik.Areas.CompanyAdmin.ViewModels;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Services.Documents;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

public partial class CompanySettingsController
{
    [HttpGet]
    public async Task<IActionResult> Documents(
        [FromServices] ICompanyDocumentAppearanceService documentAppearance,
        CancellationToken ct)
    {
        (CompanyBusinessScopeHelper.CompanyScope? scope, IActionResult? redirect) =
            await ResolveHubScopeAsync(ct);
        if (redirect != null)
        {
            return redirect;
        }

        CompanyDocumentAppearanceEditor editor =
            await documentAppearance.GetEditorAsync(scope!.CompanyNetworkId, ct);

        ViewData["Title"] = "هوية المستندات";
        ViewBag.HubActiveSection = "documents";
        return View(new CompanySettingsDocumentsFormViewModel
        {
            CompanyName = editor.CompanyName,
            PreviewLogoPath = string.IsNullOrWhiteSpace(editor.CustomLogoPath)
                ? editor.NetworkLogoPath
                : editor.CustomLogoPath,
            StampImagePath = editor.StampImagePath,
            SignatureImagePath = editor.SignatureImagePath,
            ShowLogo = editor.ShowLogo,
            PrimaryColor = editor.PrimaryColor,
            FooterText = editor.FooterText,
            ShowGeneratedAt = editor.ShowGeneratedAt
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Documents(
        CompanySettingsDocumentsFormViewModel model,
        [FromServices] ICompanyDocumentAppearanceService documentAppearance,
        CancellationToken ct)
    {
        (CompanyBusinessScopeHelper.CompanyScope? scope, IActionResult? redirect) =
            await ResolveHubScopeAsync(ct);
        if (redirect != null)
        {
            return redirect;
        }

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return Challenge();
        }

        CompanyDocumentAppearanceEditor current =
            await documentAppearance.GetEditorAsync(scope!.CompanyNetworkId, ct);

        foreach (IFormFile? file in new[] { model.StampFile, model.SignatureFile })
        {
            if (file is not { Length: > 0 })
            {
                continue;
            }

            if (ImageUploadRules.IsTooLarge(file) || !ImageUploadRules.IsAllowedLogoImage(file))
            {
                TempData["Error"] = ImageUploadRules.IsTooLarge(file)
                    ? ImageUploadRules.MaxImageSizeMessage
                    : ImageUploadRules.UnsupportedLogoImageMessage;
                return RedirectToAction(nameof(Documents));
            }
        }

        await documentAppearance.SaveAsync(
            scope.CompanyNetworkId,
            user.Id,
            new CompanyDocumentAppearanceSaveCommand
            {
                HeaderLayout = current.HeaderLayout,
                ShowLogo = model.ShowLogo,
                UseNetworkLogo = current.UseNetworkLogo,
                PrimaryColor = string.IsNullOrWhiteSpace(model.PrimaryColor)
                    ? current.PrimaryColor
                    : model.PrimaryColor.Trim(),
                TableHeaderColor = current.TableHeaderColor,
                WatermarkMode = current.WatermarkMode,
                WatermarkText = current.WatermarkText,
                WatermarkOpacityPercent = current.WatermarkOpacityPercent,
                TableDensity = current.TableDensity,
                StripedRows = current.StripedRows,
                FooterText = string.IsNullOrWhiteSpace(model.FooterText) ? null : model.FooterText.Trim(),
                ShowGeneratedAt = model.ShowGeneratedAt,
                StampFile = model.StampFile,
                SignatureFile = model.SignatureFile,
                RemoveStamp = model.RemoveStamp,
                RemoveSignature = model.RemoveSignature
            },
            ct);

        TempData["Success"] = "تم حفظ إعدادات هوية المستندات البسيطة. تصميم لوحة النظام لم يتغيّر.";
        return RedirectToAction(nameof(Documents));
    }
}
