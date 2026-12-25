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
        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null)
            {
                TempData["ErrorMessage"] = "لم يتم تحديد بروفايل";
                return RedirectToAction(nameof(Index));
            }

            try
            {
                ApplicationUser? user = await _userManager.GetUserAsync(User);
                int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

                if (!networkId.HasValue)
                {
                    TempData["Error"] = AppMessages.SelectNetworkFirst;
                    return RedirectToAction("Index", "Network");
                }

                Profile? profile = await _context.Profiles
                    .FirstOrDefaultAsync(p => p.Id == id && p.NetworkId == networkId.Value);
                if (profile == null)
                {
                    TempData["ErrorMessage"] = "البروفايل المطلوب غير موجود";
                    return RedirectToAction(nameof(Index));
                }

                await LoadEditViewData();

                // إضافة قيم Enum
                ViewData["ProfileTypes"] = Enum.GetValues<ProfileType>()
                    .Select(e => new
                    {
                        Value = e,
                        Text = e.ToString(),
                        Description = GetEnumDescription(e)
                    })
                    .ToList();

                ViewData["BillingCycles"] = Enum.GetValues<BillingCycle>()
                    .Select(e => new
                    {
                        Value = e,
                        Text = e.ToString(),
                        Description = GetEnumDescription(e)
                    })
                    .ToList();

                return View(profile);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ خطأ في تحميل صفحة تعديل البروفايل {ProfileId}", id);
                TempData["ErrorMessage"] = MikroTikProfileErrorFormatter.Format("خطأ في تحميل الصفحة", ex);
                return RedirectToAction(nameof(Index));
            }
        }

        // POST: Profile/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, Profile profile)
        {
            if (id != profile.Id)
            {
                TempData["ErrorMessage"] = "معرف البروفايل غير متطابق";
                return RedirectToAction(nameof(Index));
            }

            try
            {
                if (!ModelState.IsValid)
                {
                    await LoadEditViewData();
                    return View(profile);
                }

                ApplicationUser? user = await _userManager.GetUserAsync(User);
                int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

                if (!networkId.HasValue)
                {
                    TempData["Error"] = AppMessages.SelectNetworkFirst;
                    await LoadEditViewData();
                    return View(profile);
                }

                Profile? existingProfile = await _context.Profiles
                    .FirstOrDefaultAsync(p => p.Id == id && p.NetworkId == networkId.Value);

                if (existingProfile == null)
                {
                    TempData["ErrorMessage"] = "البروفايل المطلوب غير موجود";
                    return RedirectToAction(nameof(Index));
                }

                // التحقق من تغيير السعر
                if (existingProfile.Price != profile.Price)
                {
                    decimal systemVatPercentage = await _profileCompanyWallet.ResolveSystemProfileVatPercentageAsync();
                    ProfilePriceHistory priceHistory = new ProfilePriceHistory
                    {
                        ProfileId = profile.Id,
                        OldPrice = existingProfile.Price,
                        NewPrice = profile.Price,
                        OldVATPercentage = existingProfile.VATPercentage,
                        NewVATPercentage = systemVatPercentage,
                        ChangeReason = "تعديل السعر من لوحة التحكم",
                        ChangeDate = DateTime.Now,
                        ChangedBy = User.Identity?.Name ?? "System"
                    };
                    _context.ProfilePriceHistories.Add(priceHistory);
                }

                // التحقق من تغيير الاسم إذا كان البروفايل متزامناً
                string? oldName = null;
                if (existingProfile.Name != profile.Name && existingProfile.IsSyncedWithMikroTik)
                {
                    oldName = existingProfile.Name;
                }

                // تحديث في MikroTik إذا كان البروفايل متزامناً
                if (profile.IsSyncedWithMikroTik && profile.MikroTikServerId > 0)
                {
                    try
                    {
                        _logger.LogInformation("🔄 محاولة تحديث البروفايل {ProfileName} في MikroTik...", profile.Name);

                        await _mikroTikService.UpdateProfileInMikroTik(
                            profile.MikroTikServerId,
                            profile,
                            oldName);

                        profile.LastSyncDate = DateTime.Now;
                        _logger.LogInformation("✅ تم تحديث البروفايل {ProfileName} في MikroTik بنجاح", profile.Name);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "❌ فشل تحديث البروفايل في MikroTik: {ErrorMessage}", ex.Message);
                        profile.IsSyncedWithMikroTik = false;
                        TempData["WarningMessage"] = MikroTikProfileErrorFormatter.Format("تم تحديث البروفايل في قاعدة البيانات ولكن فشل تحديثه في MikroTik", ex);
                    }
                }

                profile.UpdatedDate = DateTime.Now;
                profile.NetworkId = networkId.Value;
                profile.VATPercentage = await _profileCompanyWallet.ResolveSystemProfileVatPercentageAsync();

                DateTime? previousLastSync = existingProfile.LastSyncDate;
                _context.Entry(existingProfile).CurrentValues.SetValues(profile);
                existingProfile.NetworkId = networkId.Value;
                if (!profile.LastSyncDate.HasValue)
                {
                    existingProfile.LastSyncDate = previousLastSync;
                }

                await _context.SaveChangesAsync();

                TempData["SuccessMessage"] = AppMessages.OperationSuccess;
                return RedirectToAction(nameof(Index), new { serverId = existingProfile.MikroTikServerId });
            }
            catch (DbUpdateConcurrencyException ex)
            {
                if (!ProfileExists(profile.Id))
                {
                    TempData["ErrorMessage"] = "البروفايل المطلوب غير موجود";
                    return RedirectToAction(nameof(Index));
                }
                else
                {
                    _logger.LogError(ex, "❌ خطأ في تحديث البروفايل {ProfileId}", id);
                    TempData["ErrorMessage"] = MikroTikProfileErrorFormatter.Format("خطأ في التحديث", ex);
                    await LoadEditViewData();
                    return View(profile);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ خطأ في تحديث البروفايل {ProfileId}", id);
                TempData["ErrorMessage"] = MikroTikProfileErrorFormatter.Format("فشل تحديث البروفايل", ex);
                await LoadEditViewData();
                return View(profile);
            }
        }

        // GET: Profile/Delete/5
        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null)
            {
                TempData["ErrorMessage"] = "لم يتم تحديد بروفايل";
                return RedirectToAction(nameof(Index));
            }

            try
            {
                ApplicationUser? user = await _userManager.GetUserAsync(User);
                int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, user);

                if (!networkId.HasValue)
                {
                    TempData["Error"] = AppMessages.SelectNetworkFirst;
                    return RedirectToAction("Index", "Network");
                }

                Profile? profile = await _context.Profiles
                    .Where(p => p.NetworkId == networkId.Value)
                    .Include(p => p.MikroTikServer)
                    .FirstOrDefaultAsync(m => m.Id == id);

                if (profile == null)
                {
                    TempData["ErrorMessage"] = "البروفايل المطلوب غير موجود";
                    return RedirectToAction(nameof(Index));
                }

                // التحقق من وجود عملاء مرتبطين في نفس الشبكة
                int clientsCount = await _context.Clients
                    .CountAsync(c => c.ProfileId == id && c.NetworkId == networkId.Value);
                ViewData["ClientsCount"] = clientsCount;

                if (clientsCount > 0)
                {
                    ViewBag.ErrorMessage = $"لا يمكن حذف هذا البروفايل لأنه مرتبط بـ {clientsCount} عميل.";
                    ViewBag.ClientsList = await _context.Clients
                        .Where(c => c.ProfileId == id && c.NetworkId == networkId.Value)
                        .Take(10)
                        .Select(c => c.Name)
                        .ToListAsync();
                }

                return View(profile);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ خطأ في تحميل صفحة حذف البروفايل {ProfileId}", id);
                TempData["ErrorMessage"] = MikroTikProfileErrorFormatter.Format("خطأ في تحميل الصفحة", ex);
                return RedirectToAction(nameof(Index));
            }
        }

        // POST: Profile/DeleteConfirmed
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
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

                Profile? profile = await _context.Profiles
                    .FirstOrDefaultAsync(p => p.Id == id && p.NetworkId == networkId.Value);
                if (profile == null)
                {
                    TempData["ErrorMessage"] = "البروفايل المطلوب غير موجود";
                    return RedirectToAction(nameof(Index));
                }

                // التحقق من وجود عملاء مرتبطين في نفس الشبكة
                int clientsCount = await _context.Clients
                    .CountAsync(c => c.ProfileId == id && c.NetworkId == networkId.Value);
                if (clientsCount > 0)
                {
                    TempData["ErrorMessage"] = $"لا يمكن حذف هذا البروفايل لأنه مرتبط بـ {clientsCount} عميل.";
                    return RedirectToAction(nameof(Delete), new { id });
                }

                // حذف من MikroTik إذا كان البروفايل متزامناً
                if (profile.IsSyncedWithMikroTik && profile.MikroTikServerId > 0)
                {
                    try
                    {
                        await _mikroTikService.DeleteProfileFromMikroTik(
                            profile.MikroTikServerId,
                            profile.Name);

                        _logger.LogInformation("✅ تم حذف البروفايل {ProfileName} من MikroTik بنجاح", profile.Name);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "⚠️ فشل حذف البروفايل من MikroTik: {ErrorMessage}", ex.Message);
                        TempData["WarningMessage"] = MikroTikProfileErrorFormatter.Format("تم حذف البروفايل من قاعدة البيانات ولكن حدث خطأ في حذفه من MikroTik", ex);
                    }
                }

                // حذف من قاعدة البيانات
                _context.Profiles.Remove(profile);
                await _context.SaveChangesAsync();

                TempData["SuccessMessage"] = AppMessages.OperationSuccess;
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ خطأ في حذف البروفايل {ProfileId}", id);
                TempData["ErrorMessage"] = MikroTikProfileErrorFormatter.Format("فشل حذف البروفايل", ex);
                return RedirectToAction(nameof(Delete), new { id });
            }
        }
    }
}
