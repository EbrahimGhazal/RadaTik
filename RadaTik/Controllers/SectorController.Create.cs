using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using RadaTik.Constants;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Helpers;
using RadaTik.Security;
using RadaTik.Services.PricingPreview;
using RadaTik.Services;
using RadaTik.Services.MikroTik;
using RadaTik.Services.PricingPolicies;
using RadaTik.Services.SectorRadio;
using RadaTik.ViewModels.Sector;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace RadaTik.Controllers
{

    public partial class SectorController
    {

        // POST: Sector/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequirePermission("Sectors.Create")]
        public async Task<IActionResult> Create(Sector sector)
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

            if (!networkId.HasValue)
            {
                TempData["Error"] = AppMessages.SelectNetworkFirst;
                return RedirectToAction("Index", "Network");
            }

            if (ModelState.IsValid)
            {
                // ربط القطاع بالشبكة
                sector.NetworkId = networkId.Value;

                // التحقق من وجود خادم MikroTik في نفس الشبكة
                MikroTikServer? mikrotikServer = await _context.MikroTikServers
                    .FirstOrDefaultAsync(m => m.Id == sector.MikroTikServerId && m.NetworkId == networkId.Value);

                if (mikrotikServer == null)
                {
                    ModelState.AddModelError("MikroTikServerId", "خادم MikroTik غير موجود في هذه الشبكة");
                    List<MikroTikServer> servers = await _context.MikroTikServers
                        .Where(s => s.NetworkId == networkId.Value)
                        .ToListAsync();
                    ViewBag.MikroTikServers = new SelectList(servers, "Id", "Name");
                    ViewBag.NetworkId = networkId.Value;
                    await LoadSectorCreatePricingNoteAsync(networkId.Value);
                    return View(sector);
                }

                string currentArea = Convert.ToString(RouteData.Values["area"]) ?? string.Empty;
                bool isEmployeeAreaRequest = string.Equals(currentArea, "CompanyEmployee", StringComparison.OrdinalIgnoreCase);
                bool isEmployeePathRequest = (Request.Path.Value ?? string.Empty)
                    .StartsWith("/employee/", StringComparison.OrdinalIgnoreCase);
                bool isCompanyEmployee =
                    isEmployeeAreaRequest ||
                    isEmployeePathRequest ||
                    await _userManager.IsInRoleAsync(user!, RoleNames.CompanyEmployee) ||
                    await _userManager.IsInRoleAsync(user!, RoleNames.EmployeeLegacy);

                SenderCreateOutcome outcome = await _senderPricingOrchestrator.HandleSectorCreationAsync(
                    sector,
                    networkId.Value,
                    user!.Id,
                    isCompanyEmployee);

                if (!outcome.Success)
                {
                    TempData["Error"] = outcome.ErrorMessage ?? "تعذر تنفيذ عملية إضافة المرسل حالياً.";
                    return RedirectToAction(nameof(Index));
                }

                TempData["Success"] = outcome.Message;
                return RedirectToAction(nameof(Index));
            }

            List<MikroTikServer> allServers = await _context.MikroTikServers
                .Where(s => s.NetworkId == networkId.Value)
                .ToListAsync();
            ViewBag.MikroTikServers = new SelectList(allServers, "Id", "Name");
            ViewBag.NetworkId = networkId.Value;
            await LoadSectorCreatePricingNoteAsync(networkId.Value);
            return View(sector);
        }

        private async Task LoadSectorCreatePricingNoteAsync(int selectedNetworkId)
        {
            try
            {
                Network? selectedNetwork = await _context.Networks
                    .AsNoTracking()
                    .FirstOrDefaultAsync(n => n.Id == selectedNetworkId);
                int companyNetworkId = selectedNetwork?.ParentNetworkId ?? selectedNetworkId;
                UsageImportChargeEstimate estimate = await _usageChargeService.EstimateImportChargeAsync(
                    companyNetworkId,
                    PricingChargeUnit.PerSector,
                    1);
                CreatePricingPreviewResult preview = await _pricingPreviewService.BuildAsync(
                    selectedNetworkId,
                    FeatureKeys.Sectors,
                    PricingChargeUnit.PerSector,
                    PricingPreviewCounterKeys.Sectors);
                PricingPreviewViewBagMapper.Apply(ViewData, "SectorCreate", preview);

                ViewBag.SectorCreateChargeHasPricing = estimate.HasCharge;
                ViewBag.SectorCreateChargeAmount = estimate.RequiredAmountSyp;
                ViewBag.SectorCreateChargeWalletBalance = estimate.WalletBalance > 0m ? estimate.WalletBalance : 0m;
            }
            catch
            {
                ViewBag.SectorCreateChargeHasPricing = false;
                ViewBag.SectorCreateChargeAmount = 0m;
                ViewBag.SectorCreateChargeWalletBalance = 0m;
                PricingPreviewViewBagMapper.Apply(ViewData, "SectorCreate", PricingPreviewViewBagMapper.Empty());
            }
        }

        // GET: Sector/Edit/5
        [RequirePermission("Sectors.Edit")]
        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            ApplicationUser? user = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

            if (!networkId.HasValue)
            {
                TempData["Error"] = AppMessages.SelectNetworkFirst;
                return RedirectToAction("Index", "Network");
            }

            Sector? sector = await _context.Sectors
                .FirstOrDefaultAsync(s => s.Id == id && s.NetworkId == networkId.Value);
            if (sector == null)
            {
                return NotFound();
            }

            List<MikroTikServer> servers = await _context.MikroTikServers
                .Where(s => s.NetworkId == networkId.Value)
                .ToListAsync();
            ViewBag.MikroTikServers = new SelectList(servers, "Id", "Name", sector.MikroTikServerId);
            ViewBag.NetworkId = networkId.Value;
            return View(sector);
        }

        // POST: Sector/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequirePermission("Sectors.Edit")]
        public async Task<IActionResult> Edit(int id, Sector sector)
        {
            if (id != sector.Id)
            {
                return NotFound();
            }

            ApplicationUser? user = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

            if (!networkId.HasValue)
            {
                TempData["Error"] = AppMessages.SelectNetworkFirst;
                return RedirectToAction("Index", "Network");
            }

            // التحقق من أن القطاع يتبع الشبكة المحددة
            Sector? existingSector = await _context.Sectors
                .FirstOrDefaultAsync(s => s.Id == id && s.NetworkId == networkId.Value);
            if (existingSector == null)
            {
                return NotFound();
            }

            if (ModelState.IsValid)
            {
                try
                {
                    sector.NetworkId = networkId.Value; // التأكد من ربطه بالشبكة
                    // لا تستخدم Update(sector): existingSector محمّل ومُتتبّع بالفعل — نسخ القيم إليه فقط
                    _context.Entry(existingSector).CurrentValues.SetValues(sector);
                    await _context.SaveChangesAsync();
                    TempData["Success"] = AppMessages.OperationSuccess;
                }
                catch (DbUpdateConcurrencyException)
                {
                    if (!SectorExists(sector.Id))
                    {
                        return NotFound();
                    }
                    else
                    {
                        throw;
                    }
                }
                return RedirectToAction(nameof(Index));
            }
            List<MikroTikServer> servers = await _context.MikroTikServers
                .Where(s => s.NetworkId == networkId.Value)
                .ToListAsync();
            ViewBag.MikroTikServers = new SelectList(servers, "Id", "Name", sector.MikroTikServerId);
            ViewBag.NetworkId = networkId.Value;
            return View(sector);
        }

        // GET: Sector/Delete/5
        [RequirePermission("Sectors.Delete")]
        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            ApplicationUser? user = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

            if (!networkId.HasValue)
            {
                TempData["Error"] = AppMessages.SelectNetworkFirst;
                return RedirectToAction("Index", "Network");
            }

            Sector? sector = await _context.Sectors
                .Where(s => s.NetworkId == networkId.Value)
                .Include(s => s.MikroTikServer)
                .FirstOrDefaultAsync(m => m.Id == id);
            if (sector == null)
            {
                return NotFound();
            }

            return View(sector);
        }

        // POST: Sector/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        [RequirePermission("Sectors.Delete")]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

            if (!networkId.HasValue)
            {
                TempData["Error"] = AppMessages.SelectNetworkFirst;
                return RedirectToAction("Index", "Network");
            }

            Sector? sector = await _context.Sectors
                .FirstOrDefaultAsync(s => s.Id == id && s.NetworkId == networkId.Value);
            if (sector != null)
            {
                // SQL Server rejects CASCADE here (Sector -> Events + Samples both touch Events via SetNull).
                // Remove radio telemetry explicitly before deleting the sector row.
                await _context.SectorRadioEvents
                    .Where(e => e.SectorId == id)
                    .ExecuteDeleteAsync();
                await _context.SectorRadioMetricSamples
                    .Where(s => s.SectorId == id)
                    .ExecuteDeleteAsync();

                _context.Sectors.Remove(sector);
                await _context.SaveChangesAsync();
                TempData["Success"] = AppMessages.OperationSuccess;
            }
            return RedirectToAction(nameof(Index));
        }
    }
}
