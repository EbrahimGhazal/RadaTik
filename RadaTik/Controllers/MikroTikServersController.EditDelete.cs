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
        // GET: MikroTikServers/Edit/5
        [RequirePermission("MikroTikServers.Edit")]
        public async Task<IActionResult> Edit(int? id)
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

            MikroTikServer? mikrotikServer = await _context.MikroTikServers
                .FirstOrDefaultAsync(m => m.Id == id && m.NetworkId == networkId.Value);
            if (mikrotikServer == null)
            {
                return NotFound();
            }
            return View(mikrotikServer);
        }

        // POST: MikroTikServers/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequirePermission("MikroTikServers.Edit")]
        public async Task<IActionResult> Edit(int id, [Bind("Id,Name,Host,Port,UseApiSsl,User,Pass,Notes,UserID,IsActive,CreatedAt")] MikroTikServer mikrotikServer)
        {
            if (id != mikrotikServer.Id)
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

            // التحقق من أن الخادم يتبع شبكة المستخدم (وجلب الكيان المُتتبَّع لتحديثه)
            MikroTikServer? existingServer = await _context.MikroTikServers
                .FirstOrDefaultAsync(m => m.Id == id && m.NetworkId == networkId.Value);
            if (existingServer == null)
            {
                return NotFound();
            }

            // إذا ترك المستخدم كلمة المرور فارغة = الإبقاء على الكلمة الحالية
            if (string.IsNullOrWhiteSpace(mikrotikServer.Pass))
            {
                mikrotikServer.Pass = existingServer.Pass;
                ModelState.Remove("Pass");
            }

            if (ModelState.IsValid)
            {
                try
                {
                    string hostKey = (mikrotikServer.Host ?? string.Empty).Trim();
                    NormalizeApiSslEndpoint(mikrotikServer);
                    bool duplicateEndpoint = await _context.MikroTikServers
                        .AsNoTracking()
                        .AnyAsync(s =>
                            s.Id != id
                            && s.NetworkId == networkId.Value
                            && s.Port == mikrotikServer.Port
                            && s.Host.ToLower() == hostKey.ToLower());
                    if (duplicateEndpoint)
                    {
                        ModelState.AddModelError(string.Empty,
                            "يوجد بالفعل خادم بنفس اسم المضيف ونفس المنفذ في هذه الشبكة. غيّر المضيف أو المنفذ.");
                        return View(mikrotikServer);
                    }

                    bool transportChanged =
                        !string.Equals(existingServer.Host, hostKey, StringComparison.OrdinalIgnoreCase)
                        || existingServer.Port != mikrotikServer.Port
                        || existingServer.UseApiSsl != (mikrotikServer.UseApiSsl || mikrotikServer.Port == 8729)
                        || !string.Equals(existingServer.User, mikrotikServer.User, StringComparison.Ordinal)
                        || !string.Equals(existingServer.Pass, mikrotikServer.Pass, StringComparison.Ordinal);

                    if (transportChanged)
                    {
                        MikroTikServer probe = new()
                        {
                            Host = hostKey,
                            Port = mikrotikServer.Port,
                            UseApiSsl = mikrotikServer.UseApiSsl || mikrotikServer.Port == 8729,
                            User = mikrotikServer.User,
                            Pass = mikrotikServer.Pass
                        };
                        if (!TryVerifyApiSslConnection(probe, out string sslError))
                        {
                            ModelState.AddModelError(string.Empty, sslError);
                            return View(mikrotikServer);
                        }
                    }

                    existingServer.Name = mikrotikServer.Name;
                    existingServer.Host = hostKey;
                    existingServer.Port = mikrotikServer.Port;
                    existingServer.UseApiSsl = mikrotikServer.UseApiSsl || mikrotikServer.Port == 8729;
                    existingServer.User = mikrotikServer.User;
                    existingServer.Pass = mikrotikServer.Pass;
                    existingServer.Notes = mikrotikServer.Notes;
                    existingServer.UserID = mikrotikServer.UserID;
                    existingServer.IsActive = mikrotikServer.IsActive;
                    existingServer.CreatedAt = mikrotikServer.CreatedAt;
                    existingServer.NetworkId = networkId.Value;
                    existingServer.UpdatedAt = DateTime.Now;

                    await _context.SaveChangesAsync();

                    TempData["Success"] = AppMessages.OperationSuccess;
                    return RedirectToAction(nameof(Index));
                }
                catch (DbUpdateConcurrencyException)
                {
                    if (!MikroTikServerExists(mikrotikServer.Id))
                    {
                        return NotFound();
                    }
                    ModelState.AddModelError(string.Empty, "تم تعديل السجل من جهة أخرى. أعد تحميل الصفحة وحاول مرة أخرى.");
                    return View(mikrotikServer);
                }
                catch (DbUpdateException ex)
                {
                    _logger.LogError(ex, "خطأ في تحديث الخادم {Id}", id);
                    ModelState.AddModelError(string.Empty, "حدث خطأ أثناء تحديث البيانات. تحقق من عدم تكرار المضيف والمنفذ في نفس الشبكة.");
                    return View(mikrotikServer);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "خطأ في تحديث الخادم {Id}", id);
                    ModelState.AddModelError(string.Empty, "حدث خطأ أثناء تحديث البيانات.");
                    return View(mikrotikServer);
                }
            }
            return View(mikrotikServer);
        }

        // GET: MikroTikServers/Delete/5
        [RequirePermission("MikroTikServers.Delete")]
        public async Task<IActionResult> Delete(int? id)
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

            MikroTikServer? mikrotikServer = await _context.MikroTikServers
                .FirstOrDefaultAsync(m => m.Id == id && m.NetworkId == networkId.Value);
            if (mikrotikServer == null)
            {
                return NotFound();
            }

            return View(mikrotikServer);
        }

        // POST: MikroTikServers/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        [RequirePermission("MikroTikServers.Delete")]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            try
            {
                ApplicationUser? user = await _userManager.GetUserAsync(User);
                int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);
                if (user == null || !networkId.HasValue)
                {
                    TempData["Error"] = AppMessages.SelectNetworkFirst;
                    return RedirectToAction("Index", "Network");
                }

                MikroTikServer? mikrotikServer = await _context.MikroTikServers
                    .FirstOrDefaultAsync(m => m.Id == id && m.NetworkId == networkId.Value);
                if (mikrotikServer != null)
                {
                    // التحقق من وجود قطاعات مرتبطة بهذا الخادم
                    bool hasSectors = await _context.Sectors.AnyAsync(s => s.MikroTikServerId == id);

                    if (hasSectors)
                    {
                        TempData["Error"] = "❌ لا يمكن حذف هذا الخادم لأنه مرتبط بقطاعات. الرجاء إزالة القطاعات أولاً.";
                        return RedirectToAction(nameof(Index));
                    }

                    _context.MikroTikServers.Remove(mikrotikServer);
                    await _context.SaveChangesAsync();

                    TempData["Success"] = AppMessages.OperationSuccess;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "خطأ في حذف الخادم");
                TempData["Error"] = "❌ حدث خطأ أثناء حذف الخادم";
            }

            return RedirectToAction(nameof(Index));
        }

        private bool MikroTikServerExists(int id)
        {
            return _context.MikroTikServers.Any(e => e.Id == id);
        }
    }
}
