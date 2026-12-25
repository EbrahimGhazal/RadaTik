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
        public async Task<IActionResult> Receivers(int? id)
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
                .Include(s => s.Receivers)
                .ThenInclude(r => r.Clients)
                .FirstOrDefaultAsync(m => m.Id == id);

            if (sector == null)
            {
                return NotFound();
            }

            ViewBag.SectorName = sector.Name;
            return View(sector.Receivers.ToList());
        }

        // GET: Sector/Users/5 - عرض المستخدمين التابعين للقطاع
        [RequirePermission("Sectors.View")]
        public async Task<IActionResult> Users(int? id)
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
                .Include(s => s.Receivers)
                .ThenInclude(r => r.Clients)
                .FirstOrDefaultAsync(m => m.Id == id);

            if (sector == null)
            {
                return NotFound();
            }

            List<Client> users = sector.Receivers
                .SelectMany(r => r.Clients)
                .ToList();

            ViewBag.SectorName = sector.Name;
            ViewBag.SectorId = sector.Id;
            return View(users);
        }

        // دالة لحساب IP التالي بناءً على آخر IP في نفس خادم MikroTik
        [HttpGet]
        [RequirePermission("Sectors.View")]
        public async Task<IActionResult> GetNextIP(int mikrotikServerId)
        {
            try
            {
                ApplicationUser? user = await _userManager.GetUserAsync(User);
                int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

                if (!networkId.HasValue)
                {
                    return Json(new { success = false, message = "يرجى تحديد شبكة أولاً" });
                }

                // التحقق من أن الخادم يتبع الشبكة المحددة
                MikroTikServer? server = await _context.MikroTikServers
                    .FirstOrDefaultAsync(s => s.Id == mikrotikServerId && s.NetworkId == networkId.Value);

                if (server == null)
                {
                    return Json(new { success = false, message = "الخادم غير موجود في هذه الشبكة" });
                }

                // البحث عن آخر قطاع لنفس خادم MikroTik في نفس الشبكة
                Sector? lastSector = await _context.Sectors
                    .Where(s => s.MikroTikServerId == mikrotikServerId && s.NetworkId == networkId.Value)
                    .OrderByDescending(s => s.Id)
                    .FirstOrDefaultAsync();

                string nextIP;

                if (lastSector != null)
                {
                    // إذا وجد قطاع، توليد IP جديد بناءً على آخر IP
                    nextIP = GenerateNextIP(lastSector.IPAddress ?? "10.1.1.10");
                }
                else
                {
                    // إذا لم يكن هناك قطاعات لهذا الخادم، نبدأ بـ 10.1.1.10
                    nextIP = "10.1.1.10";
                }

                return Json(new { success = true, nextIP = nextIP });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        [HttpGet]
        [RequirePermission("Sectors.Create")]
        public async Task<IActionResult> GetElevation(double lat, double lng, CancellationToken ct = default)
        {
            if (lat < -90 || lat > 90 || lng < -180 || lng > 180)
            {
                return Json(new { success = false, message = "إحداثيات الموقع غير صالحة." });
            }

            try
            {
                double? elevation = await _lineOfSight.LookupElevationAtAsync(lat, lng, ct);
                if (!elevation.HasValue)
                {
                    return Json(new
                    {
                        success = false,
                        message = "تعذر الوصول إلى خدمة الارتفاع حالياً. يمكنك إدخال الارتفاع يدوياً."
                    });
                }

                return Json(new { success = true, elevation = Math.Round(elevation.Value, 2) });
            }
            catch
            {
                return Json(new { success = false, message = "حدث خطأ أثناء جلب الارتفاع من الخدمة الخارجية." });
            }
        }
    }
}
