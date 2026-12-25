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
        public async Task<IActionResult> ViewMikroTikProfiles(int serverId)
        {
            try
            {
                ApplicationUser? user = await _userManager.GetUserAsync(User);
                int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

                if (!networkId.HasValue)
                {
                    TempData["Error"] = AppMessages.SelectNetworkFirst;
                    return RedirectToAction("Index", "Network");
                }

                MikroTikServer? server = await _context.MikroTikServers
                    .FirstOrDefaultAsync(s => s.Id == serverId && s.NetworkId == networkId.Value);

                if (server == null)
                {
                    TempData["ErrorMessage"] = "الخادم غير موجود أو ليس لديك صلاحية للوصول إليه";
                    return RedirectToAction(nameof(Index));
                }

                List<MikroTikProfileInfo> profiles = await _mikroTikService.GetProfilesFromMikroTik(serverId);
                ViewBag.MikroTikServer = server;
                ViewBag.AllServers = await _context.MikroTikServers
                    .Where(s => s.IsActive && s.NetworkId == networkId.Value)
                    .ToListAsync();

                return View(profiles);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ خطأ في جلب البروفايلات من MikroTik للخادم {ServerId}", serverId);
                TempData["ErrorMessage"] = MikroTikProfileErrorFormatter.Format("فشل جلب البروفايلات من MikroTik", ex);
                return RedirectToAction(nameof(Index));
            }
        }

        // GET: Profile/SyncFromMikroTik
        public async Task<IActionResult> SyncFromMikroTik(int serverId, bool importAsInactive = false, decimal defaultPrice = 100m)
        {
            try
            {
                ApplicationUser? user = await _userManager.GetUserAsync(User);
                int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

                if (!networkId.HasValue)
                {
                    TempData["Error"] = AppMessages.SelectNetworkFirst;
                    return RedirectToAction("Index", "Network");
                }

                ProfileSyncFromMikroTikOutcome outcome = await _profileMikroTikSync.SyncFromMikroTikAsync(new ProfileSyncFromMikroTikCommand
                {
                    ServerId = serverId,
                    NetworkId = networkId.Value,
                    ActorUserId = user!.Id,
                    ImportAsInactive = importAsInactive,
                    DefaultPrice = defaultPrice
                });

                switch (outcome.Status)
                {
                    case ProfileSyncFromMikroTikStatus.Success:
                        TempData["SuccessMessage"] = outcome.Message;
                        if (outcome.SyncResult != null)
                        {
                            ApplyProfileSyncFailureWarning(outcome.SyncResult);
                        }
                        break;
                    case ProfileSyncFromMikroTikStatus.Info:
                    case ProfileSyncFromMikroTikStatus.NoImportable:
                        TempData["InfoMessage"] = outcome.Message;
                        break;
                    default:
                        TempData["ErrorMessage"] = outcome.Message;
                        break;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ خطأ في مزامنة البروفايلات من MikroTik للخادم {ServerId}", serverId);
                TempData["ErrorMessage"] = MikroTikProfileErrorFormatter.Format("فشلت المزامنة", ex);
            }

            return RedirectToAction(nameof(Index), new { serverId });
        }

        // GET: Profile/SyncFromMikroTikJson — استيراد خادم واحد مع نتيجة JSON لتقدم الواجهة
        [HttpGet]
        public async Task<IActionResult> SyncFromMikroTikJson(int serverId, bool importAsInactive = false, decimal defaultPrice = 100m)
        {
            try
            {
                ApplicationUser? user = await _userManager.GetUserAsync(User);
                int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

                if (!networkId.HasValue)
                {
                    return Json(new { success = false, status = "NetworkRequired", message = AppMessages.SelectNetworkFirst });
                }

                MikroTikServer? server = await _context.MikroTikServers
                    .AsNoTracking()
                    .FirstOrDefaultAsync(s => s.Id == serverId);
                string serverLabel = server?.Name ?? $"#{serverId}";
                int syncNetworkId = server?.NetworkId ?? networkId.Value;

                if (server == null ||
                    !server.NetworkId.HasValue ||
                    !await NetworkHelper.IsNetworkAccessibleAsync(HttpContext, _context, user, syncNetworkId))
                {
                    return Json(new
                    {
                        success = false,
                        status = nameof(ProfileSyncFromMikroTikStatus.ServerNotFound),
                        serverId,
                        serverName = serverLabel,
                        message = "الخادم غير موجود أو ليس لديك صلاحية للوصول إليه"
                    });
                }

                // نستخدم NetworkId الخاص بالخادم (وليس فقط شبكة الجلسة) حتى يعمل الاستيراد
                // عندما تكون الخوادم على شبكة فرعية ضمن نطاق صلاحية المدير.
                ProfileSyncFromMikroTikOutcome outcome = await _profileMikroTikSync.SyncFromMikroTikAsync(new ProfileSyncFromMikroTikCommand
                {
                    ServerId = serverId,
                    NetworkId = syncNetworkId,
                    ActorUserId = user!.Id,
                    ImportAsInactive = importAsInactive,
                    DefaultPrice = defaultPrice
                });

                bool ok = outcome.Status is ProfileSyncFromMikroTikStatus.Success
                    or ProfileSyncFromMikroTikStatus.Info
                    or ProfileSyncFromMikroTikStatus.NoImportable;

                return Json(new
                {
                    success = ok,
                    status = outcome.Status.ToString(),
                    serverId,
                    serverName = serverLabel,
                    message = outcome.Message,
                    chargedAmount = outcome.ChargedAmount
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ خطأ في مزامنة البروفايلات من MikroTik (JSON) للخادم {ServerId}", serverId);
                return Json(new
                {
                    success = false,
                    status = "Error",
                    serverId,
                    message = MikroTikProfileErrorFormatter.Format("فشلت المزامنة", ex)
                });
            }
        }

        // GET: Profile/SyncFromMikroTikMany
        // لا ننفّذ الاستيراد هنا (طلب طويل يسبب مهلة/صفحة بيضاء لعدة خوادم).
        // نعيد التوجيه لصفحة Index لتشغيل الاستيراد تدريجياً عبر AJAX مع شريط تقدّم.
        [HttpGet]
        public IActionResult SyncFromMikroTikMany(int[] serverIds)
        {
            int[] ids = (serverIds ?? Array.Empty<int>()).Where(id => id > 0).Distinct().ToArray();
            if (ids.Length == 0)
            {
                TempData["ErrorMessage"] = "الرجاء اختيار خادم MikroTik واحد على الأقل.";
                return RedirectToAction(nameof(Index));
            }

            return RedirectToAction(nameof(Index), new { importServerIds = string.Join(",", ids) });
        }

        // GET: Profile/SyncToMikroTik
        public async Task<IActionResult> SyncToMikroTik(int serverId)
        {
            try
            {
                ApplicationUser? user = await _userManager.GetUserAsync(User);
                int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

                if (!networkId.HasValue)
                {
                    TempData["Error"] = AppMessages.SelectNetworkFirst;
                    return RedirectToAction("Index", "Network");
                }

                // التحقق من أن الخادم يتبع الشبكة المحددة
                MikroTikServer? server = await _context.MikroTikServers
                    .FirstOrDefaultAsync(s => s.Id == serverId && s.NetworkId == networkId.Value);

                if (server == null)
                {
                    TempData["ErrorMessage"] = "الخادم غير موجود أو ليس لديك صلاحية للوصول إليه";
                    return RedirectToAction(nameof(Index));
                }

                SyncResult result = await _mikroTikService.SyncFromDatabaseToMikroTik(serverId, networkId.Value);

                if (result.Success)
                {
                    TempData["SuccessMessage"] = result.Message;
                    ApplyProfileSyncFailureWarning(result);
                }
                else
                {
                    TempData["ErrorMessage"] = MikroTikProfileErrorFormatter.Sanitize(result.Message, "فشلت المزامنة");
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ خطأ في مزامنة البروفايلات إلى MikroTik للخادم {ServerId}", serverId);
                TempData["ErrorMessage"] = MikroTikProfileErrorFormatter.Format("فشلت المزامنة", ex);
            }

            return RedirectToAction(nameof(Index), new { serverId });
        }

        // GET: Profile/TwoWaySync
        public async Task<IActionResult> TwoWaySync(int serverId, decimal defaultImportPrice = 100m)
        {
            try
            {
                ApplicationUser? user = await _userManager.GetUserAsync(User);
                int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

                if (!networkId.HasValue)
                {
                    TempData["Error"] = AppMessages.SelectNetworkFirst;
                    return RedirectToAction("Index", "Network");
                }

                // التحقق من أن الخادم يتبع الشبكة المحددة
                MikroTikServer? server = await _context.MikroTikServers
                    .FirstOrDefaultAsync(s => s.Id == serverId && s.NetworkId == networkId.Value);

                if (server == null)
                {
                    TempData["ErrorMessage"] = "الخادم غير موجود أو ليس لديك صلاحية للوصول إليه";
                    return RedirectToAction(nameof(Index));
                }

                if (defaultImportPrice < 0m)
                {
                    defaultImportPrice = 0m;
                }

                if (defaultImportPrice > 1_000_000m)
                {
                    defaultImportPrice = 1_000_000m;
                }

                SyncResult result = await _mikroTikService.TwoWaySync(serverId, networkId.Value, defaultImportPrice);

                if (result.Success)
                {
                    TempData["SuccessMessage"] = result.Message;
                    ApplyProfileSyncFailureWarning(result);
                }
                else
                {
                    TempData["ErrorMessage"] = MikroTikProfileErrorFormatter.Sanitize(result.Message, "فشلت المزامنة");
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ خطأ في المزامنة الثنائية للخادم {ServerId}", serverId);
                TempData["ErrorMessage"] = MikroTikProfileErrorFormatter.Format("فشلت المزامنة", ex);
            }

            return RedirectToAction(nameof(Index), new { serverId });
        }
    }
}
