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
using RadaTik.ViewModels;
using System.Linq;
using System.Threading.Tasks;
using System.Text.Json;

namespace RadaTik.Controllers
{

    public partial class ReceiverController
    {

        private async Task LoadReceiverCreatePricingNoteAsync(int selectedNetworkId)
        {
            try
            {
                Network? selectedNetwork = await _context.Networks
                    .AsNoTracking()
                    .FirstOrDefaultAsync(n => n.Id == selectedNetworkId);
                int companyNetworkId = selectedNetwork?.ParentNetworkId ?? selectedNetworkId;

                UsageImportChargeEstimate estimate = await _usageChargeService.EstimateImportChargeAsync(
                    companyNetworkId,
                    PricingChargeUnit.PerReceiver,
                    1);
                CreatePricingPreviewResult preview = await _pricingPreviewService.BuildAsync(
                    selectedNetworkId,
                    FeatureKeys.Receivers,
                    PricingChargeUnit.PerReceiver,
                    PricingPreviewCounterKeys.Receivers);
                PricingPreviewViewBagMapper.Apply(ViewData, "ReceiverCreate", preview);

                ViewBag.ReceiverCreateChargeHasPricing = estimate.HasCharge;
                ViewBag.ReceiverCreateChargeAmount = estimate.RequiredAmountSyp;
                ViewBag.ReceiverCreateChargeWalletBalance = estimate.WalletBalance > 0m ? estimate.WalletBalance : 0m;
            }
            catch
            {
                ViewBag.ReceiverCreateChargeHasPricing = false;
                ViewBag.ReceiverCreateChargeAmount = 0m;
                ViewBag.ReceiverCreateChargeWalletBalance = 0m;
                PricingPreviewViewBagMapper.Apply(ViewData, "ReceiverCreate", PricingPreviewViewBagMapper.Empty());
            }
        }

        // GET: Receiver/Edit/5
        [Authorize(Roles = "NetworkAdministrator,CompanyEmployee,Employee")]
        [RequirePermission("Receivers.Edit")]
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

            Receiver? receiver = await _context.Receivers
                .Where(r => r.NetworkId == networkId.Value)
                .Include(r => r.Sector)
                    .ThenInclude(s => s.MikroTikServer)
                .FirstOrDefaultAsync(m => m.Id == id);
            if (receiver == null)
            {
                return NotFound();
            }
            List<Sector> sectors = await _context.Sectors
                .Where(s => s.NetworkId == networkId.Value && s.IsActive)
                .ToListAsync();
            ViewData["SectorId"] = new SelectList(sectors, "Id", "Name", receiver.SectorId);
            ViewBag.NetworkId = networkId.Value;
            return View(receiver);
        }

        // POST: Receiver/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "NetworkAdministrator,CompanyEmployee,Employee")]
        [RequirePermission("Receivers.Edit")]
        public async Task<IActionResult> Edit(int id, Receiver receiver)
        {
            if (id != receiver.Id)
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

            // التحقق من أن المستقبل يتبع الشبكة المحددة
            Receiver? existingReceiver = await _context.Receivers
                .FirstOrDefaultAsync(r => r.Id == id && r.NetworkId == networkId.Value);
            if (existingReceiver == null)
            {
                return NotFound();
            }

            if (ModelState.IsValid)
            {
                try
                {
                    IList<string> userRoles = user != null
                        ? await _userManager.GetRolesAsync(user)
                        : Array.Empty<string>();
                    bool isEmployee = userRoles.Contains(RoleNames.CompanyEmployee) || userRoles.Contains(RoleNames.EmployeeLegacy);
                    if (isEmployee && user != null)
                    {
                        ReceiverEditApprovalPayload payload = new ReceiverEditApprovalPayload
                        {
                            Name = receiver.Name,
                            SectorId = receiver.SectorId,
                            IPAddress = receiver.IPAddress,
                            NetworkMask = receiver.NetworkMask,
                            Latitude = receiver.Latitude,
                            Longitude = receiver.Longitude,
                            ElevationMeters = receiver.ElevationMeters,
                            AntennaHeightAglMeters = receiver.AntennaHeightAglMeters,
                            IsActive = receiver.IsActive
                        };
                        string? requestNotes = EmployeeApprovalRequestHelper.BuildReceiverEdit(existingReceiver.Id, payload);
                        if (string.IsNullOrWhiteSpace(requestNotes))
                        {
                            TempData["Error"] = "تعذر حفظ طلب التعديل: حجم البيانات كبير جداً.";
                            return RedirectToAction(nameof(Edit), new { id });
                        }

                        await CreateEmployeeApprovalRequestAsync(
                            networkId.Value,
                            user.Id,
                            FeatureKeys.Receivers,
                            requestNotes,
                            0m);

                        TempData["Info"] = "تم تسجيل تعديل المستقبل كطلب موافقة. سيُطبق بعد اعتماد مدير الشركة.";
                        return RedirectToAction(nameof(Index));
                    }

                    // تحديث الكيان المتتبع الموجود مسبقاً بدلاً من إرفاق نسخة جديدة
                    existingReceiver.Name = receiver.Name;
                    existingReceiver.SectorId = receiver.SectorId;
                    existingReceiver.IPAddress = receiver.IPAddress;
                    existingReceiver.NetworkMask = receiver.NetworkMask;
                    existingReceiver.Latitude = receiver.Latitude;
                    existingReceiver.Longitude = receiver.Longitude;
                    existingReceiver.ElevationMeters = receiver.ElevationMeters;
                    existingReceiver.AntennaHeightAglMeters = receiver.AntennaHeightAglMeters;
                    existingReceiver.IsActive = receiver.IsActive;
                    existingReceiver.NetworkId = networkId.Value; // التأكد من ربطه بالشبكة الصحيحة

                    await _context.SaveChangesAsync();
                    TempData["Success"] = AppMessages.OperationSuccess;
                }
                catch (DbUpdateConcurrencyException)
                {
                    if (!ReceiverExists(receiver.Id))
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
            List<Sector> sectors = await _context.Sectors
                .Where(s => s.NetworkId == networkId.Value && s.IsActive)
                .ToListAsync();
            ViewData["SectorId"] = new SelectList(sectors, "Id", "Name", receiver.SectorId);
            ViewBag.NetworkId = networkId.Value;
            return View(receiver);
        }

        // GET: Receiver/Delete/5
        [Authorize(Roles = "NetworkAdministrator")]
        [RequirePermission("Receivers.Delete")]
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

            Receiver? receiver = await _context.Receivers
                .Where(r => r.NetworkId == networkId.Value)
                .Include(r => r.Sector)
                    .ThenInclude(s => s.MikroTikServer)
                .Include(r => r.Clients)
                .FirstOrDefaultAsync(m => m.Id == id);
            if (receiver == null)
            {
                return NotFound();
            }

            return View(receiver);
        }

        // POST: Receiver/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "NetworkAdministrator")]
        [RequirePermission("Receivers.Delete")]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

            if (!networkId.HasValue)
            {
                TempData["Error"] = AppMessages.SelectNetworkFirst;
                return RedirectToAction("Index", "Network");
            }

            Receiver? receiver = await _context.Receivers
                .FirstOrDefaultAsync(r => r.Id == id && r.NetworkId == networkId.Value);
            if (receiver != null)
            {
                _context.Receivers.Remove(receiver);
                await _context.SaveChangesAsync();
                TempData["Success"] = AppMessages.OperationSuccess;
            }
            return RedirectToAction(nameof(Index));
        }

        // API: الحصول على قناع الشبكة للقطاع المحدد
        [HttpGet]
        [RequirePermission("Receivers.View")]
        public async Task<IActionResult> GetSectorNetworkMask(int sectorId)
        {
            try
            {
                ApplicationUser? user = await _userManager.GetUserAsync(User);
                int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

                if (!networkId.HasValue)
                {
                    return Json(new { success = false, message = "يرجى تحديد شبكة أولاً" });
                }

                IList<string> userRoles = user != null
                    ? await _userManager.GetRolesAsync(user)
                    : Array.Empty<string>();
                bool isCompanyAdmin = userRoles.Contains(RoleNames.NetworkAdministrator);
                IReadOnlyCollection<int> sectorScope = await ResolveReceiverSectorScopeAsync(networkId.Value, isCompanyAdmin);

                Sector? sector = await _context.Sectors
                    .AsNoTracking()
                    .FirstOrDefaultAsync(s =>
                        s.Id == sectorId &&
                        s.NetworkId.HasValue &&
                        sectorScope.Contains(s.NetworkId.Value));

                if (sector != null && !string.IsNullOrEmpty(sector.NetworkMask))
                {
                    return Json(new { success = true, networkMask = sector.NetworkMask });
                }
                return Json(new { success = false, message = "القطاع غير موجود أو لا يحتوي على قناع شبكة" });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        // API: توليد IP التالي للمستقبل بناءً على القطاع
        [HttpGet]
        [RequirePermission("Receivers.View")]
        public async Task<IActionResult> GetNextReceiverIP(int sectorId)
        {
            try
            {
                ApplicationUser? user = await _userManager.GetUserAsync(User);
                int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

                if (!networkId.HasValue)
                {
                    return Json(new { success = false, message = "يرجى تحديد شبكة أولاً" });
                }

                IList<string> userRoles = user != null
                    ? await _userManager.GetRolesAsync(user)
                    : Array.Empty<string>();
                bool isCompanyAdmin = userRoles.Contains(RoleNames.NetworkAdministrator);
                IReadOnlyCollection<int> sectorScope = await ResolveReceiverSectorScopeAsync(networkId.Value, isCompanyAdmin);

                // التحقق من أن القطاع ضمن نطاق الشبكة/الشركة
                Sector? sector = await _context.Sectors
                    .AsNoTracking()
                    .FirstOrDefaultAsync(s =>
                        s.Id == sectorId &&
                        s.NetworkId.HasValue &&
                        sectorScope.Contains(s.NetworkId.Value));

                if (sector == null)
                {
                    return Json(new { success = false, message = "القطاع غير موجود في هذه الشبكة" });
                }

                // آخر مستقبل مُدخل لنفس القطاع (بحسب تاريخ الإدخال ثم المعرف)
                Receiver? lastReceiver = await _context.Receivers
                    .AsNoTracking()
                    .Where(r => r.SectorId == sectorId)
                    .OrderByDescending(r => r.CreatedDate)
                    .ThenByDescending(r => r.Id)
                    .FirstOrDefaultAsync();

                string nextIP;

                if (lastReceiver != null)
                {
                    nextIP = GenerateNextReceiverIP(lastReceiver.IPAddress);
                }
                else if (!string.IsNullOrEmpty(sector.IPAddress))
                {
                    string[] sectorIPParts = sector.IPAddress.Split('.');
                    nextIP = sectorIPParts.Length == 4
                        ? $"{sectorIPParts[0]}.{sectorIPParts[1]}.{sectorIPParts[2]}.100"
                        : "192.168.1.100";
                }
                else
                {
                    nextIP = "192.168.1.100";
                }

                return Json(new
                {
                    success = true,
                    nextIP,
                    networkMask = sector.NetworkMask
                });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }
    }
}
