using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;

namespace RadaTik.Controllers;

public partial class ClientsController
{
    /// <summary>
    /// إظهار كلمة سر النظام وكلمة سر MikroTik بعد التحقق من كلمة مرور مدير الشركة.
    /// لا تُرسل كلمات السر في صفحة Details نفسها.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = $"{RoleNames.NetworkAdministrator},{RoleNames.SystemAdministrator}")]
    public async Task<IActionResult> RevealPasswords(int id, string? adminPassword, CancellationToken ct = default)
    {
        ApplicationUser? admin = await _userManager.GetUserAsync(User);
        if (admin == null)
        {
            return Json(new { success = false, status = "Unauthorized", message = "يجب تسجيل الدخول." });
        }

        if (string.IsNullOrWhiteSpace(adminPassword))
        {
            return Json(new { success = false, status = "PasswordRequired", message = "أدخل كلمة مرور مدير الشركة للمتابعة." });
        }

        if (await _userManager.IsLockedOutAsync(admin))
        {
            return Json(new
            {
                success = false,
                status = "LockedOut",
                message = "الحساب مقفل مؤقتاً بسبب محاولات فاشلة. حاول لاحقاً."
            });
        }

        bool passwordOk = await _userManager.CheckPasswordAsync(admin, adminPassword);
        if (!passwordOk)
        {
            await _userManager.AccessFailedAsync(admin);
            _logger.LogWarning(
                "فشل التحقق من كلمة مرور المدير عند محاولة كشف كلمات سر المشترك {ClientId} بواسطة {AdminId}",
                id,
                admin.Id);
            return Json(new
            {
                success = false,
                status = "InvalidPassword",
                message = "كلمة مرور مدير الشركة غير صحيحة."
            });
        }

        await _userManager.ResetAccessFailedCountAsync(admin);

        int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, admin);
        if (!networkId.HasValue)
        {
            return Json(new { success = false, status = "NetworkRequired", message = "يرجى تحديد شبكة أولاً." });
        }

        Client? client = await _context.Clients
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id && c.NetworkId == networkId.Value, ct);
        if (client == null)
        {
            return Json(new { success = false, status = "NotFound", message = "المشترك غير موجود." });
        }

        string? systemPassword = null;
        try
        {
            systemPassword = SensitiveDataProtector.ToPlaintext(client.Password);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "تعذر فك تشفير كلمة سر النظام للمشترك {ClientId}", id);
        }

        string? mikrotikPassword = null;
        string? mikrotikError = null;
        List<int> serverIdsToTry = [];
        if (client.ActiveServingServerId is int activeId && activeId > 0)
        {
            serverIdsToTry.Add(activeId);
        }

        if (client.MikroTikServerId is int homeId && homeId > 0 && !serverIdsToTry.Contains(homeId))
        {
            serverIdsToTry.Add(homeId);
        }

        if (serverIdsToTry.Count > 0 && !string.IsNullOrWhiteSpace(client.UserName))
        {
            foreach (int serverId in serverIdsToTry)
            {
                try
                {
                    Task<Client?> mtTask = _app.MikroTikPppoe.GetPPPoEUserInfo(client.UserName, serverId);
                    Task timeout = Task.Delay(TimeSpan.FromSeconds(8), ct);
                    Task completed = await Task.WhenAny(mtTask, timeout);
                    if (completed != mtTask)
                    {
                        mikrotikError = "انتهت مهلة الاتصال بسيرفر MikroTik.";
                        continue;
                    }

                    Client? mtUser = await mtTask;
                    if (!string.IsNullOrWhiteSpace(mtUser?.Password))
                    {
                        mikrotikPassword = mtUser.Password;
                        mikrotikError = null;
                        break;
                    }

                    mikrotikError = mtUser == null
                        ? "الحساب غير موجود على سيرفر MikroTik."
                        : "لم يُرجع السيرفر كلمة السر.";
                }
                catch (Exception ex)
                {
                    mikrotikError = MikroTikErrorFormatter.Format("تعذر قراءة كلمة السر من MikroTik", ex.Message);
                }
            }
        }
        else
        {
            mikrotikError = "لا يوجد سيرفر MikroTik أو اسم مستخدم مرتبط بهذا المشترك.";
        }

        _logger.LogInformation(
            "تم كشف كلمات سر المشترك {ClientId} بعد تحقق مدير الشركة {AdminId}",
            id,
            admin.Id);

        return Json(new
        {
            success = true,
            systemPassword = systemPassword ?? string.Empty,
            systemPasswordAvailable = !string.IsNullOrEmpty(systemPassword),
            mikrotikPassword = mikrotikPassword ?? string.Empty,
            mikrotikPasswordAvailable = !string.IsNullOrEmpty(mikrotikPassword),
            mikrotikError
        });
    }
}
