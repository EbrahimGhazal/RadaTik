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

        // POST: Profile/ImportFromMikroTik
        [HttpPost]
        public async Task<IActionResult> ImportFromMikroTik(ImportProfileViewModel model)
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
                    .FirstOrDefaultAsync(s => s.Id == model.MikroTikServerId && s.NetworkId == networkId.Value);

                if (server == null)
                {
                    TempData["ErrorMessage"] = "الخادم غير موجود أو ليس لديك صلاحية للوصول إليه";
                    return RedirectToAction(nameof(Index));
                }

                if (model.SelectedProfileIds == null || model.SelectedProfileIds.Count == 0)
                {
                    TempData["ErrorMessage"] = "لم تقم باختيار أي بروفايل للاستيراد";
                    return RedirectToAction(nameof(ViewMikroTikProfiles), new { serverId = model.MikroTikServerId });
                }

                Network? selectedNetwork = await _context.Networks
                    .AsNoTracking()
                    .FirstOrDefaultAsync(n => n.Id == networkId.Value);
                int companyNetworkId = selectedNetwork?.ParentNetworkId ?? networkId.Value;

                ImportProfilesPreviewResult importPreview = await _mikroTikService.BuildProfilesImportPreviewAsync(model.MikroTikServerId, networkId.Value);
                if (importPreview.ImportableProfilesCount <= 0)
                {
                    TempData["InfoMessage"] = "لا يوجد بروفايلات جديدة للاستيراد من هذا السيرفر. إذا أردت تحديث البروفايلات الحالية استخدم «المزامنة الثنائية».";
                    return RedirectToAction(nameof(Index));
                }

                List<MikroTikProfileInfo> mikrotikProfiles = await _mikroTikService.GetProfilesFromMikroTik(model.MikroTikServerId);
                HashSet<string> existingNames = (await _context.Profiles
                    .AsNoTracking()
                    .Where(p => p.MikroTikServerId == model.MikroTikServerId && p.NetworkId == networkId.Value && !string.IsNullOrEmpty(p.Name))
                    .Select(p => p.Name)
                    .ToListAsync())
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                int selectedImportableCount = mikrotikProfiles
                    .Where(p => model.SelectedProfileIds.Contains(p.Id) && !existingNames.Contains(p.Name))
                    .Count();

                ProfileImportChargeEstimate importCharge = await _profileImportPricing.CalculateProfileChargeAsync(companyNetworkId, selectedImportableCount);
                if (!importCharge.HasSufficientBalance)
                {
                    TempData["ErrorMessage"] =
                        $"❌ لا يمكن تنفيذ الاستيراد: الرصيد الحالي ({importCharge.WalletBalance:N2}) أقل من المبلغ المطلوب ({importCharge.TotalCharge:N2}) ل.س.ج.";
                    return RedirectToAction(nameof(Index));
                }

                int importedCount = 0;
                List<string> failedProfiles = new List<string>();

                foreach (string profileId in model.SelectedProfileIds)
                {
                    try
                    {
                        MikroTikProfileInfo? mtProfile = mikrotikProfiles.FirstOrDefault(p => p.Id == profileId);
                        if (mtProfile != null)
                        {
                            // التحقق من عدم وجود البروفايل مسبقاً في نفس الشبكة
                            Profile? existingProfile = await _context.Profiles
                                .FirstOrDefaultAsync(p => p.Name == mtProfile.Name && p.MikroTikServerId == model.MikroTikServerId && p.NetworkId == networkId.Value);

                            if (existingProfile == null)
                            {
                                Profile newProfile = new Profile
                                {
                                    Name = mtProfile.Name,
                                    Description = $"مستورد من MikroTik - {DateTime.Now:yyyy-MM-dd}",
                                    Type = GetProfileTypeFromService(mtProfile.Service),
                                    BillingCycle = BillingCycle.Monthly,
                                    Price = model.SetDefaultPrice ? model.DefaultPrice : 0,
                                    VATPercentage = await _profileCompanyWallet.ResolveSystemProfileVatPercentageAsync(),
                                    DownloadSpeed = 10, // قيمة افتراضية
                                    DownloadSpeedUnit = SpeedUnit.Mbps,
                                    MikroTikLocalAddress = mtProfile.LocalAddress,
                                    MikroTikRemoteAddress = mtProfile.RemoteAddress,
                                    MikroTikRateLimit = mtProfile.RateLimit,
                                    MikroTikOnlyOne = mtProfile.OnlyOne,
                                    MikroTikService = mtProfile.Service,
                                    MikroTikServerId = model.MikroTikServerId,
                                    MikroTikProfileId = mtProfile.Id,
                                    NetworkId = networkId.Value, // ربط البروفايل بالشبكة
                                    IsSyncedWithMikroTik = true,
                                    IsActive = !model.ImportAsInactive,
                                    CreatedDate = DateTime.Now,
                                    UpdatedDate = DateTime.Now,
                                    LastSyncDate = DateTime.Now
                                };

                                _context.Profiles.Add(newProfile);
                                importedCount++;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        failedProfiles.Add($"{profileId}: {MikroTikProfileErrorFormatter.Sanitize(ex.Message, "فشل استيراد البروفايل")}");
                        _logger.LogError(ex, "❌ خطأ في استيراد البروفايل {ProfileId}", profileId);
                    }
                }

                await _context.SaveChangesAsync();

                if (importedCount > 0)
                {
                    decimal chargedAmount = await _profileCompanyWallet.ChargeCompanyForProfileUnitsAsync(
                        companyNetworkId,
                        user!.Id,
                        importedCount,
                        $"خصم استيراد بروفايلات يدوية من السيرفر #{model.MikroTikServerId}");
                    TempData["SuccessMessage"] = chargedAmount > 0m
                        ? $"تم استيراد {importedCount} بروفايل بنجاح، وتم خصم {chargedAmount:N2} ل.س.ج حسب تسعير السرعة/البروفايل المعتمد من مدير النظام."
                        : $"تم استيراد {importedCount} بروفايل بنجاح.";
                }

                if (failedProfiles.Count > 0)
                {
                    TempData["WarningMessage"] = $"فشل استيراد {failedProfiles.Count} بروفايل";
                }

                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ خطأ في استيراد البروفايلات");
                TempData["ErrorMessage"] = MikroTikProfileErrorFormatter.Format("فشل استيراد البروفايلات", ex);
                return RedirectToAction(nameof(ViewMikroTikProfiles), new { serverId = model.MikroTikServerId });
            }
        }
    }
}
