using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services.Clients;
using ApplicationUser = RadaTik.Models.ApplicationUser;

namespace RadaTik.Controllers;

public partial class ClientsController
{
    /// <summary>
    /// إرجاع اسم المستخدم وكلمة سر النظام لنسخ سريع من قائمة المشتركين.
    /// متاح لمدير الشركة / مدير النظام ضمن نطاق الشبكة الحالية فقط.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = $"{RoleNames.NetworkAdministrator},{RoleNames.SystemAdministrator}")]
    public async Task<IActionResult> GetCopyCredentials(int id, CancellationToken ct = default)
    {
        ApplicationUser? actor = await _userManager.GetUserAsync(User);
        if (actor == null)
        {
            return Json(new { success = false, message = "يجب تسجيل الدخول." });
        }

        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, actor);
        if (!networkId.HasValue)
        {
            return Json(new { success = false, message = "يرجى تحديد شبكة أولاً." });
        }

        ClientCopyCredentialsResult result = await _app.CredentialsCopy.GetCredentialsAsync(
            networkId.Value, id, ct);
        if (!result.Success)
        {
            return Json(new { success = false, message = result.Message });
        }

        _logger.LogInformation(
            "نسخ اعتمادات المشترك {ClientId} بواسطة {ActorId}",
            id,
            actor.Id);

        return Json(new
        {
            success = true,
            userName = result.UserName,
            password = result.Password,
            passwordAvailable = result.PasswordAvailable
        });
    }
}
