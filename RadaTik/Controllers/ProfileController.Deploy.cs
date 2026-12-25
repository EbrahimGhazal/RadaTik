using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RadaTik.Constants;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services;
using RadaTik.Services.PricingPreview;
using RadaTik.Domain.Profiles;
using RadaTik.Services.Profiles;
using RadaTik.Helpers;
using RadaTik.Security;
using RadaTik.ViewModels.Profile;
using RadaTik.Dtos.MikroTik;
using System;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.ComponentModel;
using System.Reflection;

namespace RadaTik.Controllers
{

    public partial class ProfileController
    {

        [HttpGet]
        public async Task<IActionResult> Deploy(int id)
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
            if (!networkId.HasValue)
            {
                TempData["Error"] = AppMessages.SelectNetworkFirst;
                return RedirectToAction(nameof(Index));
            }

            Network? selectedNetwork = await _context.Networks.AsNoTracking().FirstOrDefaultAsync(n => n.Id == networkId.Value);
            int companyNetworkId = selectedNetwork?.ParentNetworkId ?? networkId.Value;

            CompanyProfileCatalog? catalog = await _context.CompanyProfileCatalogs
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == id && c.CompanyNetworkId == companyNetworkId);
            if (catalog == null)
            {
                return NotFound();
            }

            HashSet<int> deployedServerIds = await _context.Profiles
                .AsNoTracking()
                .Where(p => p.CompanyProfileCatalogId == id)
                .Select(p => p.MikroTikServerId)
                .ToHashSetAsync();

            List<MikroTikServer> servers = await _catalogService.GetDeployableServersAsync(networkId.Value, id);
            ProfileCatalogDeployViewModel vm = new()
            {
                CatalogId = catalog.Id,
                CatalogName = catalog.Name,
                Servers = servers.Select(s => new ServerDeployOption
                {
                    ServerId = s.Id,
                    ServerName = s.Name ?? $"#{s.Id}",
                    Host = s.Host,
                    AlreadyDeployed = deployedServerIds.Contains(s.Id)
                }).ToList()
            };

            ViewData["Title"] = $"نشر البروفايل — {catalog.Name}";
            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Deploy(int id, int[]? deployToServerIds)
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
            if (!networkId.HasValue || user == null)
            {
                TempData["Error"] = AppMessages.SelectNetworkFirst;
                return RedirectToAction(nameof(Index));
            }

            int[] serverIds = deployToServerIds?.Where(s => s > 0).Distinct().ToArray() ?? Array.Empty<int>();
            if (serverIds.Length == 0)
            {
                TempData["Error"] = "اختر سيرفراً واحداً على الأقل.";
                return RedirectToAction(nameof(Deploy), new { id });
            }

            Network? selectedNetwork = await _context.Networks.AsNoTracking().FirstOrDefaultAsync(n => n.Id == networkId.Value);
            int companyNetworkId = selectedNetwork?.ParentNetworkId ?? networkId.Value;

            ProfileImportChargeEstimate charge =
                await _profileImportPricing.CalculateProfileChargeAsync(companyNetworkId, serverIds.Length);
            if (!charge.HasSufficientBalance)
            {
                TempData["Error"] =
                    $"الرصيد غير كافٍ. المطلوب {charge.TotalCharge:N2} ل.س.ج والمتاح {charge.WalletBalance:N2} ل.س.ج.";
                return RedirectToAction(nameof(Deploy), new { id });
            }

            CompanyProfileCatalog? catalog = await _context.CompanyProfileCatalogs
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == id);
            CompanyProfileCatalogService.CatalogOperationResult result =
                await _catalogService.DeployCatalogToServersAsync(id, serverIds, networkId.Value);

            if (!result.Success)
            {
                TempData["Error"] = result.ErrorMessage;
                return RedirectToAction(nameof(Deploy), new { id });
            }

            decimal chargedAmount = await _profileCompanyWallet.ChargeCompanyForProfileUnitsAsync(
                companyNetworkId,
                user.Id,
                result.DeployedCount,
                $"خصم نشر بروفايل «{catalog?.Name ?? id.ToString()}» على {result.DeployedCount} سيرفر");

            string message = $"تم النشر على {result.DeployedCount} سيرفر جديد.";
            if (chargedAmount > 0m)
            {
                message += $" تم خصم {chargedAmount:N2} ل.س.ج.";
            }

            if (result.Warnings.Count > 0)
            {
                message += " " + string.Join(" ", result.Warnings);
            }

            TempData["SuccessMessage"] = message;
            return RedirectToAction(nameof(Index));
        }
    }
}
