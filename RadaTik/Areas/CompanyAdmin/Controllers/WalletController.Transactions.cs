using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using global::RadaTik.Constants;
using global::RadaTik.Data;
using global::RadaTik.Helpers;
using global::RadaTik.Models;
using global::RadaTik.Security;
using global::RadaTik.Services;
using global::RadaTik.ViewModels.CompanyAdmin;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

public partial class WalletController
{

    [HttpGet]
    public async Task<IActionResult> Transactions()
    {
        ViewData["Title"] = "عمليات التعبئة";

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null || !user.NetworkId.HasValue)
        {
            TempData["Info"] = "يرجى إنشاء شبكة أولاً قبل استخدام المحفظة.";
            return RedirectToAction("Create", "Network", new { area = "CompanyAdmin" });
        }

        int? selectedNetworkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
        if (!selectedNetworkId.HasValue)
        {
            TempData["Error"] = AppMessages.SelectNetworkFirst;
            return RedirectToAction("Index", "Network", new { area = "CompanyAdmin" });
        }

        ViewBag.Networks = await NetworkHelper.GetAvailableNetworksAsync(_context, user, _userManager);
        ViewBag.CurrentNetworkId = selectedNetworkId;

        Network? selectedNetwork = await _context.Networks.AsNoTracking().FirstOrDefaultAsync(n => n.Id == selectedNetworkId.Value);
        if (selectedNetwork == null)
        {
            TempData["Error"] = "تعذر العثور على الشبكة المحددة.";
            return RedirectToAction("Index", "Network", new { area = "CompanyAdmin" });
        }

        int effectiveNetworkId = selectedNetwork.ParentNetworkId ?? selectedNetwork.Id;
        Network? effectiveNetwork = (selectedNetwork.ParentNetworkId.HasValue)
            ? await _context.Networks.AsNoTracking().FirstOrDefaultAsync(n => n.Id == effectiveNetworkId)
            : selectedNetwork;

        List<NetworkWalletTransaction> txs = await _context.NetworkWalletTransactions
            .AsNoTracking()
            .Include(t => t.CreatedByUser)
            .Where(t => t.NetworkId == effectiveNetworkId)
            .OrderByDescending(t => t.CreatedAt)
            .Take(500)
            .ToListAsync();

        CompanyWalletTransactionsViewModel vm = new CompanyWalletTransactionsViewModel
        {
            EffectiveCompanyNetworkId = effectiveNetworkId,
            EffectiveCompanyNetworkName = effectiveNetwork?.Name ?? selectedNetwork.Name,
            CompanyBalance = effectiveNetwork?.Balance ?? 0m,
            CompanyBalanceUsd = effectiveNetwork?.BalanceUsd ?? 0m,
            Transactions = txs
        };

        return View(vm);
    }
}
