using Microsoft.AspNetCore.Mvc;
using RadaTik.Constants;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Services.Profiles;

namespace RadaTik.Controllers
{
    public partial class ProfileController
    {
        /// <summary>إظهار أو إخفاء بروفايل واحد عن المشتركين ضمن الشبكة الحالية.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleSubscriberVisibility(int id, int? serverId = null)
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
            if (!networkId.HasValue)
            {
                TempData["Error"] = AppMessages.SelectNetworkFirst;
                return RedirectToAction("Index", "Network");
            }

            try
            {
                ProfileSubscriberVisibilityResult result =
                    await _profileSubscriberVisibility.ToggleAsync(networkId.Value, id);

                if (result.Success)
                {
                    TempData["SuccessMessage"] = result.Message;
                }
                else
                {
                    TempData["ErrorMessage"] = result.Message;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "فشل تبديل ظهور البروفايل {ProfileId} للمشتركين", id);
                TempData["ErrorMessage"] = "تعذر تحديث ظهور البروفايل للمشتركين.";
            }

            return RedirectToAction(nameof(Index), new { serverId });
        }

        /// <summary>إظهار أو إخفاء مجموعة بروفايلات عن المشتركين ضمن الشبكة الحالية.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> BulkSetSubscriberVisibilityJson(
            [FromForm] List<int>? profileIds,
            [FromForm] bool visible)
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
                ProfileSubscriberVisibilityResult result =
                    await _profileSubscriberVisibility.SetVisibilityAsync(
                        networkId.Value,
                        profileIds ?? [],
                        visible);

                return Json(new
                {
                    success = result.Success,
                    message = result.Message,
                    updatedCount = result.UpdatedCount,
                    visible = result.Visible
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "فشل التحديث الجماعي لظهور البروفايلات للمشتركين في الشبكة {NetworkId}", networkId);
                return StatusCode(500, new { success = false, message = "حدث خطأ أثناء تحديث ظهور البروفايلات." });
            }
        }
    }
}
