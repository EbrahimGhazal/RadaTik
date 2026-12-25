using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RadaTik.Areas.CompanyAdmin.ViewModels;
using RadaTik.Helpers;
using RadaTik.Models;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

public partial class CompanySettingsController
{
    [HttpGet]
    public async Task<IActionResult> Basics(CancellationToken ct)
    {
        (CompanyBusinessScopeHelper.CompanyScope? scope, IActionResult? redirect) =
            await ResolveHubScopeAsync(ct);
        if (redirect != null)
        {
            return redirect;
        }

        Network? network = await _context.Networks.AsNoTracking()
            .FirstOrDefaultAsync(n => n.Id == scope!.CompanyNetworkId, ct);
        if (network == null)
        {
            TempData["Error"] = "تعذر العثور على بيانات الشركة.";
            return RedirectToAction(nameof(Index));
        }

        ViewData["Title"] = "بيانات الشركة";
        ViewBag.HubActiveSection = "basics";
        return View(MapBasics(network));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Basics(
        CompanySettingsBasicsFormViewModel model,
        [FromServices] IWebHostEnvironment environment,
        CancellationToken ct)
    {
        (CompanyBusinessScopeHelper.CompanyScope? scope, IActionResult? redirect) =
            await ResolveHubScopeAsync(ct);
        if (redirect != null)
        {
            return redirect;
        }

        if (model.NetworkId != scope!.CompanyNetworkId)
        {
            return Forbid();
        }

        if (ImageUploadRules.IsTooLarge(model.LogoFile))
        {
            ModelState.AddModelError(nameof(model.LogoFile), ImageUploadRules.MaxNetworkLogoSizeMessage);
        }
        else if (model.LogoFile is { Length: > 0 } && !ImageUploadRules.IsAllowedLogoImage(model.LogoFile))
        {
            ModelState.AddModelError(nameof(model.LogoFile), ImageUploadRules.UnsupportedLogoImageMessage);
        }

        Network? network = await _context.Networks.FirstOrDefaultAsync(n => n.Id == scope.CompanyNetworkId, ct);
        if (network == null)
        {
            TempData["Error"] = "تعذر العثور على بيانات الشركة.";
            return RedirectToAction(nameof(Index));
        }

        ViewData["Title"] = "بيانات الشركة";
        ViewBag.HubActiveSection = "basics";

        if (!ModelState.IsValid)
        {
            model.LogoPath = network.LogoPath;
            model.IsMainCompanyNetwork = network.ParentNetworkId == null;
            model.CompanyName = network.Name;
            return View(model);
        }

        network.Name = model.Name.Trim();
        network.Governorates = string.IsNullOrWhiteSpace(model.Governorates) ? null : model.Governorates.Trim();
        network.Notes = string.IsNullOrWhiteSpace(model.Notes) ? null : model.Notes.Trim();
        network.Status = model.Status;

        if (network.ParentNetworkId == null)
        {
            if (model.DefaultUsdToSypExchangeRate is > 0m)
            {
                network.DefaultUsdToSypExchangeRate = model.DefaultUsdToSypExchangeRate.Value;
            }

            network.VipDiscountPercent = Math.Clamp(model.VipDiscountPercent, 0m, 100m);
            network.VipGraceDays = Math.Clamp(model.VipGraceDays, 0, 365);
            network.VipSkipAutoDisable = model.VipSkipAutoDisable;
        }

        if (model.LogoFile is { Length: > 0 })
        {
            if (!string.IsNullOrEmpty(network.LogoPath))
            {
                string oldFilePath = Path.Combine(environment.WebRootPath, network.LogoPath.TrimStart('/'));
                if (System.IO.File.Exists(oldFilePath))
                {
                    System.IO.File.Delete(oldFilePath);
                }
            }

            string uploadsFolder = Path.Combine(environment.WebRootPath, "uploads", "networks");
            Directory.CreateDirectory(uploadsFolder);
            string uniqueFileName = $"{Guid.NewGuid():N}_{Path.GetFileName(model.LogoFile.FileName)}";
            string filePath = Path.Combine(uploadsFolder, uniqueFileName);
            await using (FileStream stream = new(filePath, FileMode.Create))
            {
                await model.LogoFile.CopyToAsync(stream, ct);
            }

            network.LogoPath = $"/uploads/networks/{uniqueFileName}";
        }

        await _context.SaveChangesAsync(ct);
        TempData["Success"] = "تم حفظ بيانات الشركة.";
        return RedirectToAction(nameof(Basics));
    }

    private static CompanySettingsBasicsFormViewModel MapBasics(Network network) => new()
    {
        NetworkId = network.Id,
        CompanyName = network.Name,
        Name = network.Name,
        Governorates = network.Governorates,
        Notes = network.Notes,
        Status = network.Status,
        LogoPath = network.LogoPath,
        IsMainCompanyNetwork = network.ParentNetworkId == null,
        DefaultUsdToSypExchangeRate = network.DefaultUsdToSypExchangeRate,
        VipDiscountPercent = network.VipDiscountPercent,
        VipGraceDays = network.VipGraceDays,
        VipSkipAutoDisable = network.VipSkipAutoDisable
    };
}
