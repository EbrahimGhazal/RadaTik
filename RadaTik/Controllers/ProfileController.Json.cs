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
        public async Task<IActionResult> TestSync(int serverId, int profileId)
        {
            try
            {
                ApplicationUser? user = await _userManager.GetUserAsync(User);
                int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

                if (!networkId.HasValue)
                {
                    return Json(new { success = false, message = "يرجى تحديد شبكة أولاً" });
                }

                Profile? profile = await _context.Profiles
                    .FirstOrDefaultAsync(p => p.Id == profileId && p.NetworkId == networkId.Value);

                if (profile == null)
                {
                    return Json(new { success = false, message = "البروفايل غير موجود" });
                }

                if (profile.MikroTikServerId <= 0)
                {
                    return Json(new { success = false, message = "لم يتم تحديد خادم MikroTik" });
                }

                // التحقق من أن الخادم يتبع الشبكة المحددة
                MikroTikServer? server = await _context.MikroTikServers
                    .FirstOrDefaultAsync(s => s.Id == serverId && s.NetworkId == networkId.Value);

                if (server == null)
                {
                    return Json(new { success = false, message = "الخادم غير موجود أو ليس لديك صلاحية للوصول إليه" });
                }

                // التحقق من وجود البروفايل في MikroTik
                bool exists = await _mikroTikService.CheckProfileExistsInMikroTik(
                    profile.MikroTikServerId, profile.Name);

                return Json(new
                {
                    success = true,
                    exists = exists,
                    message = exists ? "البروفايل موجود في MikroTik" : "البروفايل غير موجود في MikroTik"
                });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = MikroTikProfileErrorFormatter.Format("فشل فحص المزامنة", ex) });
            }
        }

        // ===== دوال مساعدة =====

        private void ApplyProfileSyncFailureWarning(SyncResult result)
        {
            if (result.FailedCount <= 0)
            {
                return;
            }

            string detail = result.FailedProfiles != null && result.FailedProfiles.Count > 0
                ? string.Join(" | ", result.FailedProfiles.Take(8))
                : "";
            TempData["WarningMessage"] = string.IsNullOrWhiteSpace(detail)
                ? $"فشلت مزامنة {result.FailedCount} بروفايل — راجع السجلات أو زر «فحص المزامنة» بجانب البروفايل."
                : $"تفاصيل الفشل ({result.FailedCount}): {detail}";
        }

        private bool ProfileExists(int id)
        {
            return _context.Profiles.Any(e => e.Id == id);
        }

        private async Task LoadCreateViewData()
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
            ApplyCreateFormViewData(await _profileFormViewData.BuildCreateFormDataAsync(networkId));
        }

        private async Task LoadEditViewData()
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
            ApplyEditFormViewData(await _profileFormViewData.BuildEditFormDataAsync(networkId));
        }

        private static string GetEnumDescription(Enum value)
        {
            FieldInfo? field = value.GetType().GetField(value.ToString());
            DescriptionAttribute? attribute = field?.GetCustomAttributes(typeof(DescriptionAttribute), false)
                .FirstOrDefault() as DescriptionAttribute;

            return attribute?.Description ?? value.ToString();
        }

        private static ProfileType GetProfileTypeFromService(string? service)
        {
            return service?.ToLower() switch
            {
                "pptp" => ProfileType.IPTV,
                "l2tp" => ProfileType.VoIP,
                _ => ProfileType.Internet
            };
        }

        /// <summary>تعيين سعر موحّد لمجموعة بروفايلات ضمن الشبكة الحالية.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> BulkSetPriceJson(
            [FromForm] List<int>? profileIds,
            [FromForm] decimal newPrice,
            [FromForm] string? reason)
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return Unauthorized(new { success = false, message = "يجب تسجيل الدخول." });
            }

            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
            if (!networkId.HasValue)
            {
                return BadRequest(new { success = false, message = AppMessages.SelectNetworkFirst });
            }

            try
            {
                ProfileBulkPriceUpdateResult result = await _profileBulkPricing.BulkSetPriceAsync(
                    networkId.Value,
                    profileIds ?? [],
                    newPrice,
                    user.FullName ?? user.UserName ?? user.Id,
                    reason);

                return Json(new
                {
                    success = result.Success,
                    message = result.Message,
                    updatedCount = result.UpdatedCount,
                    requestedCount = result.RequestedCount,
                    skippedCount = result.SkippedCount
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "فشل التحديث الجماعي لأسعار البروفايلات في الشبكة {NetworkId}", networkId);
                return StatusCode(500, new { success = false, message = "حدث خطأ أثناء تحديث الأسعار." });
            }
        }
    }
}
