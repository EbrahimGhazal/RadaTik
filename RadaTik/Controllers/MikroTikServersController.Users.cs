using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using RadaTik.Constants;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services;
using RadaTik.Services.Clients;
using RadaTik.Services.MikroTik;
using RadaTik.Services.PricingPreview;
using RadaTik.Services.SystemAdminPricing;
using RadaTik.Helpers;
using RadaTik.Security;
using RadaTik.ViewModels.MikroTikServers;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore.Storage;

namespace RadaTik.Controllers
{
    public partial class MikroTikServersController
    {
        public async Task<IActionResult> ActiveUsers(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            ApplicationUser? user = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
            if (user == null || !networkId.HasValue)
            {
                TempData["Error"] = AppMessages.SelectNetworkFirst;
                return RedirectToAction("Index", "Network");
            }

            MikroTikServer? server = await _context.MikroTikServers
                .FirstOrDefaultAsync(s => s.Id == id && s.NetworkId == networkId.Value);

            if (server == null)
            {
                return NotFound();
            }

            try
            {
                List<Client> activeUsers = await _mikroTikPppoe.GetActivePPPoEUsers(id.Value);
                ViewData["ServerName"] = string.IsNullOrWhiteSpace(server.Name) ? server.Host : server.Name;
                ViewData["ServerId"] = id.Value;
                return View(activeUsers);
            }
            catch (Exception ex)
            {
                TempData["Error"] = BuildFriendlyMikroTikFetchError("جلب البيانات", ex);
                return RedirectToAction(nameof(Details), new { id = id });
            }
        }

        // GET: MikroTikServers/AllUsers/5
        public async Task<IActionResult> AllUsers(int? id)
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

            MikroTikServer? server = await _context.MikroTikServers
                .FirstOrDefaultAsync(s => s.Id == id && s.NetworkId == networkId.Value);

            if (server == null)
            {
                return NotFound();
            }

            try
            {
                List<EditMikroTikUserViewModel> allUsers = await _mikroTikPppoe.GetAllUsersWithDetails(id.Value);
                ViewData["ServerName"] = string.IsNullOrWhiteSpace(server.Name) ? server.Host : server.Name;
                ViewData["ServerId"] = id.Value;

                MikroTikServerUsersImportContext importContext =
                    await _clientImport.BuildServerUsersImportContextAsync(id.Value, networkId.Value);
                ViewData["ImportPreview"] = importContext.Preview;
                ViewData["ImportEstimate"] = importContext.Estimate;
                ViewData["ClientImportUnitPrice"] = importContext.SubscriberUnitPrice;

                // تصفية المستقبلات حسب الشبكة
                List<Receiver> receivers = await _context.Receivers
                    .Where(r => r.NetworkId == networkId.Value)
                    .ToListAsync();
                ViewData["Receivers"] = new SelectList(receivers, "Id", "Name");

                return View(allUsers);
            }
            catch (Exception ex)
            {
                TempData["Error"] = BuildFriendlyMikroTikFetchError("جلب البيانات", ex);
                return RedirectToAction(nameof(Details), new { id = id });
            }
        }

        // POST: MikroTikServers/ImportAllUsersToDatabase
        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequirePermission("Clients.ImportFromServer")]
        public async Task<IActionResult> ImportAllUsersToDatabase(int serverId)
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

            if (!networkId.HasValue)
            {
                TempData["Error"] = AppMessages.SelectNetworkFirst;
                return RedirectToAction("Index", "Network");
            }

            // التأكد من أن الخادم يتبع نفس الشبكة
            MikroTikServer? server = await _context.MikroTikServers
                .FirstOrDefaultAsync(s => s.Id == serverId && s.NetworkId == networkId.Value);

            if (server == null)
            {
                return NotFound();
            }

            try
            {
                ClientImportOutcome outcome = await _clientImport.ExecuteImportAsync(
                    serverId,
                    networkId.Value,
                    user!.Id,
                    rejectWhenProfilesMissing: true);
                ApplyClientImportOutcome(outcome);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "خطأ في استيراد جميع المستخدمين من الخادم {ServerId}", serverId);
                TempData["Error"] = $"❌ خطأ في استيراد المستخدمين: {ex.Message}";
            }

            return RedirectToAction(nameof(AllUsers), new { id = serverId });
        }

        // GET: MikroTikServers/EditUser/5?userName=test
        [RequirePermission("MikroTikServers.Edit")]
        public async Task<IActionResult> EditUser(int? id, string userName)
        {
            if (id == null || string.IsNullOrEmpty(userName))
            {
                TempData["Error"] = "معرف السيرفر أو اسم المستخدم غير صالح";
                return RedirectToAction(nameof(Index));
            }

            ApplicationUser? user = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

            if (!networkId.HasValue)
            {
                TempData["Error"] = AppMessages.SelectNetworkFirst;
                return RedirectToAction("Index", "Network");
            }

            MikroTikServer? server = await _context.MikroTikServers
                .FirstOrDefaultAsync(s => s.Id == id && s.NetworkId == networkId.Value);

            if (server == null)
            {
                TempData["Error"] = "الخادم غير موجود أو ليس لديك صلاحية للوصول إليه";
                return RedirectToAction(nameof(Index));
            }

            try
            {
                // جلب بيانات المستخدم من MikroTik
                List<EditMikroTikUserViewModel> allUsers = await _mikroTikPppoe.GetAllUsersWithDetails(id.Value);
                EditMikroTikUserViewModel? mikrotikUser = allUsers.FirstOrDefault(u => u.UserName == userName);

                if (mikrotikUser == null)
                {
                    TempData["Error"] = "المستخدم غير موجود";
                    return RedirectToAction(nameof(AllUsers), new { id = id });
                }

                // جلب البروفايلات من السيرفر الحالي
                List<string> profiles = await _mikroTikProfilesService.GetProfileNamesFromMikroTik(id.Value);

                // تحويل القائمة إلى SelectListItem
                List<SelectListItem> profileItems = profiles.Select(p => new SelectListItem
                {
                    Text = p,
                    Value = p,
                    Selected = (p == mikrotikUser.ProfileName)
                }).ToList();

                // إضافة خيار افتراضي في البداية
                profileItems.Insert(0, new SelectListItem
                {
                    Text = "-- اختر البروفايل --",
                    Value = "",
                    Selected = string.IsNullOrEmpty(mikrotikUser.ProfileName)
                });

                ViewBag.ServerName = string.IsNullOrWhiteSpace(server.Name) ? server.Host : server.Name;
                ViewBag.ServerId = id.Value;

                // تصفية المستقبلات حسب الشبكة
                List<Receiver> receivers = await _context.Receivers
                    .Where(r => r.NetworkId == networkId.Value)
                    .ToListAsync();
                ViewBag.Receivers = new SelectList(receivers, "Id", "Name", mikrotikUser.ReceiverId);
                ViewBag.Profiles = profileItems;

                return View(mikrotikUser);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "خطأ في جلب بيانات المستخدم");
                TempData["Error"] = BuildFriendlyMikroTikFetchError("جلب بيانات المستخدم", ex);
                return RedirectToAction(nameof(AllUsers), new { id = id });
            }
        }

        // POST: MikroTikServers/EditUser/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequirePermission("MikroTikServers.Edit")]
        public async Task<IActionResult> EditUser(int id, EditMikroTikUserViewModel model)
        {
            if (id != model.MikroTikServerId)
            {
                TempData["Error"] = "معرف السيرفر غير متطابق";
                return RedirectToAction(nameof(AllUsers), new { id = id });
            }

            if (!ModelState.IsValid)
            {
                // إذا كانت هناك أخطاء في التحقق، إعادة تحميل البيانات
                await ReloadViewBagData(id, model);

                // جمع جميع أخطاء التحقق لعرضها
                List<string> errors = ModelState
                    .Where(x => x.Value?.Errors.Count > 0)
                    .SelectMany(x => x.Value?.Errors.Select(e => $"{x.Key}: {e.ErrorMessage}") ?? Enumerable.Empty<string>())
                    .ToList();

                if (errors.Count > 0)
                {
                    TempData["Error"] = "الرجاء تصحيح الأخطاء في النموذج: " + string.Join(" | ", errors);
                }
                else
                {
                    TempData["Error"] = "الرجاء تصحيح الأخطاء في النموذج";
                }

                return View(model);
            }

            try
            {
                // التحقق من أن البروفايل موجود في السيرفر
                if (!string.IsNullOrEmpty(model.ProfileName))
                {
                    List<string> profiles = await _mikroTikProfilesService.GetProfileNamesFromMikroTik(id);
                    if (!profiles.Contains(model.ProfileName))
                    {
                        ModelState.AddModelError("ProfileName", "البروفايل المحدد غير موجود في السيرفر");
                        await ReloadViewBagData(id, model);
                        TempData["Error"] = "البروفايل المحدد غير موجود في السيرفر";
                        return View(model);
                    }
                }

                // تحديث بيانات المستخدم
                bool result = await _mikroTikPppoe.UpdateUserFromAllUsers(model);

                if (result)
                {
                    TempData["Success"] = AppMessages.OperationSuccess;
                    return RedirectToAction(nameof(AllUsers), new { id = id });
                }
                else
                {
                    TempData["Error"] = "❌ فشل في تحديث بيانات العميل";
                    await ReloadViewBagData(id, model);
                    return View(model);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "خطأ في تحديث بيانات العميل {UserName}", model.UserName);
                await ReloadViewBagData(id, model);
                TempData["Error"] = $"❌ خطأ في التعديل: {ex.Message}";
                return View(model);
            }
        }

        private async Task ReloadViewBagData(int serverId, EditMikroTikUserViewModel model)
        {
            ApplicationUser? currentUser = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, currentUser);

            if (networkId.HasValue)
            {
                MikroTikServer? server = await _context.MikroTikServers
                    .FirstOrDefaultAsync(s => s.Id == serverId && s.NetworkId == networkId.Value);

                if (server != null)
                {
                    ViewBag.ServerName = string.IsNullOrWhiteSpace(server.Name) ? server.Host : server.Name;
                }
            }

            ViewBag.ServerId = serverId;

            // تصفية المستقبلات حسب الشبكة
            if (networkId.HasValue)
            {
                List<Receiver> receivers = await _context.Receivers
                    .Where(r => r.NetworkId == networkId.Value)
                    .ToListAsync();
                ViewBag.Receivers = new SelectList(receivers, "Id", "Name", model.ReceiverId);
            }
            else
            {
                ViewBag.Receivers = new SelectList(_context.Receivers, "Id", "Name", model.ReceiverId);
            }

            try
            {
                // جلب البروفايلات من السيرفر
                List<string> profiles = await _mikroTikProfilesService.GetProfileNamesFromMikroTik(serverId);
                List<SelectListItem> profileItems = profiles.Select(p => new SelectListItem
                {
                    Text = p,
                    Value = p,
                    Selected = (p == model.ProfileName)
                }).ToList();

                profileItems.Insert(0, new SelectListItem
                {
                    Text = "-- اختر البروفايل --",
                    Value = "",
                    Selected = string.IsNullOrEmpty(model.ProfileName)
                });

                ViewBag.Profiles = profileItems;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "خطأ في جلب البروفايلات");
                ViewBag.Profiles = new List<SelectListItem>();
            }
        }
    }
}
