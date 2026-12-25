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
        public async Task<IActionResult> TestConnection(int? id)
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
                bool isConnected = await _mikroTikPppoe.TestConnection(id.Value);
                if (isConnected)
                {
                    TempData["Success"] = AppMessages.OperationSuccess;
                }
                else
                {
                    TempData["Error"] = "✗ فشل الاتصال بالخادم";
                }
            }
            catch (Exception ex)
            {
                TempData["Error"] = $"✗ خطأ في الاتصال: {ex.Message}";
            }

            return RedirectToAction(nameof(Details), new { id = id });
        }

        // GET: MikroTikServers/Debug/5 - صفحة تصحيح الأخطاء
        public async Task<IActionResult> Debug(int? id)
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

            return View(server);
        }

        // POST: MikroTikServers/FreezeUser
        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequirePermission("MikroTikServers.Edit")]
        public async Task<IActionResult> FreezeUser(int serverId, string userName)
        {
            try
            {
                ApplicationUser? user = await _userManager.GetUserAsync(User);
                int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

                if (!networkId.HasValue)
                {
                    TempData["Error"] = AppMessages.SelectNetworkFirst;
                    return RedirectToAction(nameof(AllUsers), new { id = serverId });
                }

                // التحقق من أن الخادم يتبع الشبكة المحددة
                MikroTikServer? server = await _context.MikroTikServers
                    .FirstOrDefaultAsync(s => s.Id == serverId && s.NetworkId == networkId.Value);

                if (server == null)
                {
                    TempData["Error"] = "الخادم غير موجود أو ليس لديك صلاحية للوصول إليه";
                    return RedirectToAction(nameof(Index));
                }

                await _mikroTikPppoe.FreezeAccount(serverId, userName);

                // تحديث قاعدة البيانات إذا كان المستخدم موجودًا فيها (في نفس الشبكة)
                Client? client = await _context.Clients
                    .FirstOrDefaultAsync(c => c.UserName == userName && c.MikroTikServerId == serverId && c.NetworkId == networkId.Value);

                if (client != null)
                {
                    client.IsActive = false;
                    client.ConnectionStatus = "معطل";
                    client.LastUpdated = DateTime.Now;
                    _context.Update(client);
                    await _context.SaveChangesAsync();
                }

                TempData["Success"] = $"✅ تم تجميد حساب {userName} بنجاح";
            }
            catch (Exception ex)
            {
                TempData["Error"] = $"❌ خطأ في تجميد الحساب: {ex.Message}";
            }

            return RedirectToAction(nameof(AllUsers), new { id = serverId });
        }

        // POST: MikroTikServers/UnfreezeUser
        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequirePermission("MikroTikServers.Edit")]
        public async Task<IActionResult> UnfreezeUser(int serverId, string userName)
        {
            try
            {
                ApplicationUser? user = await _userManager.GetUserAsync(User);
                int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

                if (!networkId.HasValue)
                {
                    TempData["Error"] = AppMessages.SelectNetworkFirst;
                    return RedirectToAction(nameof(AllUsers), new { id = serverId });
                }

                // التحقق من أن الخادم يتبع الشبكة المحددة
                MikroTikServer? server = await _context.MikroTikServers
                    .FirstOrDefaultAsync(s => s.Id == serverId && s.NetworkId == networkId.Value);

                if (server == null)
                {
                    TempData["Error"] = "الخادم غير موجود أو ليس لديك صلاحية للوصول إليه";
                    return RedirectToAction(nameof(Index));
                }

                await _mikroTikPppoe.UnfreezeAccount(serverId, userName);

                // تحديث قاعدة البيانات إذا كان المستخدم موجودًا فيها (في نفس الشبكة)
                Client? client = await _context.Clients
                    .FirstOrDefaultAsync(c => c.UserName == userName && c.MikroTikServerId == serverId && c.NetworkId == networkId.Value);

                if (client != null)
                {
                    client.IsActive = true;
                    client.ConnectionStatus = "مفعل";
                    client.LastUpdated = DateTime.Now;
                    _context.Update(client);
                    await _context.SaveChangesAsync();
                }

                TempData["Success"] = $"✅ تم تفعيل حساب {userName} بنجاح";
            }
            catch (Exception ex)
            {
                TempData["Error"] = $"❌ خطأ في تفعيل الحساب: {ex.Message}";
            }

            return RedirectToAction(nameof(AllUsers), new { id = serverId });
        }
    }
}
