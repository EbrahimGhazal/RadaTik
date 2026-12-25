using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using RadaTik.Constants;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Services;
using RadaTik.Domain.FaultDiagnosis;
using RadaTik.Domain.Common;
using RadaTik.Services.ClientPortal;
using RadaTik.Services.Clients;
using RadaTik.Services.Company;
using RadaTik.Services.CustomerService;
using RadaTik.Services.MikroTik;
using RadaTik.Services.PriceOffers;
using RadaTik.Services.Traffic;
using RadaTik.ViewModels.ClientPortal;

namespace RadaTik.Controllers
{

    public partial class ClientPortalController
    {
        /// <summary>بروفايل العميل — الاسم الكامل، البريد، رقم الجوال. اسم وكلمة مرور MikroTik للقراءة فقط.</summary>
        [HttpGet]
        public async Task<IActionResult> MyProfile()
        {
            Client? client = await GetCurrentClientAsync();
            if (client == null)
            {
                TempData["Error"] = "لم يتم العثور على بيانات حسابك";
                return RedirectToAction(nameof(Index));
            }

            ApplicationUser? user = await _userManager.GetUserAsync(User);
            return View(BuildClientProfileViewModel(client, user));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MyProfile(ClientProfileViewModel model)
        {
            Client? client = await GetCurrentClientAsync();
            if (client == null)
            {
                TempData["Error"] = "لم يتم العثور على بيانات حسابك";
                return RedirectToAction(nameof(Index));
            }
            if (client.Id != model.ClientId)
            {
                TempData["Error"] = "غير مصرح بتعديل هذا الحساب";
                return RedirectToAction(nameof(Index));
            }

            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return Challenge();
            }

            if (!ModelState.IsValid)
            {
                RestoreClientProfileReadOnlyFields(model, client, user);
                return View(model);
            }

            client = await _context.Clients.FirstOrDefaultAsync(c => c.Id == client.Id);
            if (client == null)
            {
                TempData["Error"] = "لم يتم العثور على الحساب";
                return RedirectToAction(nameof(Index));
            }

            string originalUserName = client.UserName ?? "";
            string? originalPassword = client.Password;

            client.Name = model.Name?.Trim();
            client.PhoneNumber = model.PhoneNumber?.Trim();
            client.ResidenceAddress = string.IsNullOrWhiteSpace(model.ResidenceAddress) ? null : model.ResidenceAddress.Trim();
            client.Occupation = string.IsNullOrWhiteSpace(model.Occupation) ? null : model.Occupation.Trim();
            client.Workplace = string.IsNullOrWhiteSpace(model.Workplace) ? null : model.Workplace.Trim();
            client.Building = string.IsNullOrWhiteSpace(model.Building) ? null : model.Building.Trim();
            client.Floor = string.IsNullOrWhiteSpace(model.Floor) ? null : model.Floor.Trim();
            client.PowerSource = string.IsNullOrWhiteSpace(model.PowerSource) ? null : model.PowerSource.Trim();
            client.Latitude = model.Latitude;
            client.Longitude = model.Longitude;
            client.UserName = originalUserName;
            client.Password = originalPassword;
            client.LastUpdated = DateTime.Now;

            string? requestedEmail = string.IsNullOrWhiteSpace(model.Email) ? null : model.Email.Trim();
            if (!string.Equals(user.Email, requestedEmail, StringComparison.OrdinalIgnoreCase))
            {
                IdentityResult emailResult = await _userManager.SetEmailAsync(user, requestedEmail);
                if (!emailResult.Succeeded)
                {
                    foreach (IdentityError err in emailResult.Errors)
                    {
                        ModelState.AddModelError(nameof(model.Email), err.Description);
                    }

                    RestoreClientProfileReadOnlyFields(model, client, user);
                    return View(model);
                }
            }

            user.FullName = client.Name;
            user.PhoneNumber = client.PhoneNumber;
            user.LastUpdated = DateTime.Now;
            IdentityResult userUpdate = await _userManager.UpdateAsync(user);
            if (!userUpdate.Succeeded)
            {
                TempData["Error"] = string.Join(" | ", userUpdate.Errors.Select(e => e.Description));
                return RedirectToAction(nameof(MyProfile));
            }

            await _context.SaveChangesAsync();
            TempData["Success"] = AppMessages.OperationSuccess;
            return RedirectToAction(nameof(MyProfile));
        }

        private static ClientProfileViewModel BuildClientProfileViewModel(Client client, ApplicationUser? user) =>
            new()
            {
                ClientId = client.Id,
                Name = client.Name ?? user?.FullName ?? "",
                Email = user?.Email,
                PhoneNumber = client.PhoneNumber ?? user?.PhoneNumber ?? "",
                NationalId = client.SID,
                ResidenceAddress = client.ResidenceAddress,
                Occupation = client.Occupation,
                Workplace = client.Workplace,
                Building = client.Building,
                Floor = client.Floor,
                PowerSource = client.PowerSource,
                Latitude = client.Latitude,
                Longitude = client.Longitude,
                SystemUserName = user?.UserName,
                MikroTikUserName = client.UserName,
                IsVip = client.IsVip,
                VipNote = client.VipNote,
                VipSince = client.VipSince,
                VipBenefitKind = client.VipBenefitKind,
                VipDiscountPercent = client.VipDiscountPercent,
                NationalIdFrontPath = client.NationalIdFrontPath,
                NationalIdBackPath = client.NationalIdBackPath,
                ProfileName = client.ProfileDisplayName,
                IsActive = client.IsActive,
                Balance = client.Balance,
                AccountCurrency = client.AccountCurrency,
                ServiceStartDate = client.ServiceStartDate,
                ServiceEndDate = client.ServiceEndDate,
                NextBillingDate = client.NextBillingDate,
                AccountExpirationDate = client.AccountExpirationDate,
                LastRenewalDate = client.LastRenewalDate,
                CreatedDate = client.CreatedDate,
                LastUpdated = client.LastUpdated,
                LastSeenOnlineUtc = client.LastSeenOnlineUtc,
                ServerName = client.MikroTikServer?.Name,
                ServerHost = client.MikroTikServer?.Host,
                NetworkName = client.Network?.Name,
                ReceiverName = client.Receiver?.Name,
                SectorName = client.Receiver?.Sector?.Name,
                Service = client.Service,
                IpAddress = client.Address,
                MacAddress = client.MacAddress,
                ConnectionStatus = client.ConnectionStatus,
                Uptime = client.Uptime
            };

        private static void RestoreClientProfileReadOnlyFields(
            ClientProfileViewModel model,
            Client client,
            ApplicationUser? user)
        {
            model.SystemUserName = user?.UserName;
            model.MikroTikUserName = client.UserName;
            model.NationalId = client.SID;
            model.IsVip = client.IsVip;
            model.VipNote = client.VipNote;
            model.VipSince = client.VipSince;
            model.VipBenefitKind = client.VipBenefitKind;
            model.VipDiscountPercent = client.VipDiscountPercent;
            model.NationalIdFrontPath = client.NationalIdFrontPath;
            model.NationalIdBackPath = client.NationalIdBackPath;
            model.ProfileName = client.ProfileDisplayName;
            model.IsActive = client.IsActive;
            model.Balance = client.Balance;
            model.AccountCurrency = client.AccountCurrency;
            model.ServiceStartDate = client.ServiceStartDate;
            model.ServiceEndDate = client.ServiceEndDate;
            model.NextBillingDate = client.NextBillingDate;
            model.AccountExpirationDate = client.AccountExpirationDate;
            model.LastRenewalDate = client.LastRenewalDate;
            model.CreatedDate = client.CreatedDate;
            model.LastUpdated = client.LastUpdated;
            model.LastSeenOnlineUtc = client.LastSeenOnlineUtc;
            model.ServerName = client.MikroTikServer?.Name;
            model.ServerHost = client.MikroTikServer?.Host;
            model.NetworkName = client.Network?.Name;
            model.ReceiverName = client.Receiver?.Name;
            model.SectorName = client.Receiver?.Sector?.Name;
            model.Service = client.Service;
            model.IpAddress = client.Address;
            model.MacAddress = client.MacAddress;
            model.ConnectionStatus = client.ConnectionStatus;
            model.Uptime = client.Uptime;
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UploadNationalId(int id, string? side, IFormFile? image, bool remove = false)
        {
            Client? client = await GetCurrentClientAsync();
            if (client == null || client.Id != id)
            {
                TempData["Error"] = "غير مصرح بتعديل هذا الحساب";
                return RedirectToAction(nameof(MyProfile));
            }

            client = await _context.Clients.FirstOrDefaultAsync(c => c.Id == client.Id);
            if (client == null)
            {
                TempData["Error"] = "لم يتم العثور على الحساب";
                return RedirectToAction(nameof(MyProfile));
            }

            IClientNationalIdImageService images = HttpContext.RequestServices.GetRequiredService<IClientNationalIdImageService>();
            bool isFront = string.Equals(side, "front", StringComparison.OrdinalIgnoreCase);
            bool isBack = string.Equals(side, "back", StringComparison.OrdinalIgnoreCase);
            if (!isFront && !isBack)
            {
                TempData["Error"] = "حدد وجه الهوية (أمامي أو خلفي).";
                return RedirectToAction(nameof(MyProfile));
            }

            if (remove)
            {
                if (isFront)
                {
                    images.DeleteOwned(client.NationalIdFrontPath, client.Id);
                    client.NationalIdFrontPath = null;
                }
                else
                {
                    images.DeleteOwned(client.NationalIdBackPath, client.Id);
                    client.NationalIdBackPath = null;
                }

                client.LastUpdated = DateTime.Now;
                await _context.SaveChangesAsync();
                TempData["Success"] = "تم حذف صورة الهوية.";
                return RedirectToAction(nameof(MyProfile));
            }

            Domain.Common.ServiceResult<string> saved = await images.SaveAsync(client.Id, image!);
            if (!saved.IsSuccess || string.IsNullOrWhiteSpace(saved.Value))
            {
                TempData["Error"] = saved.ErrorMessage ?? "تعذر حفظ صورة الهوية.";
                return RedirectToAction(nameof(MyProfile));
            }

            if (isFront)
            {
                images.DeleteOwned(client.NationalIdFrontPath, client.Id);
                client.NationalIdFrontPath = saved.Value;
            }
            else
            {
                images.DeleteOwned(client.NationalIdBackPath, client.Id);
                client.NationalIdBackPath = saved.Value;
            }

            client.LastUpdated = DateTime.Now;
            await _context.SaveChangesAsync();
            TempData["Success"] = "تم حفظ صورة الهوية.";
            return RedirectToAction(nameof(MyProfile));
        }

        /// <summary>
        /// عرض الباقات المتاحة للمشترك (فقط سرعات السيرفر التابع له).
        /// </summary>
        [AllowAnonymous]
        public async Task<IActionResult> AvailablePlans()
        {
            Client? currentClient = null;
            if (User.Identity?.IsAuthenticated == true)
            {
                currentClient = await GetCurrentClientAsync();
            }

            IQueryable<Profile> profilesQuery = _context.Profiles
                .Where(p => p.IsActive && p.IsVisibleToSubscriber);

            if (currentClient != null)
            {
                if (!currentClient.MikroTikServerId.HasValue)
                {
                    ViewBag.CurrentClient = currentClient;
                    ViewBag.CurrentProfileId = currentClient.ProfileId;
                    TempData["Warning"] = "حسابك غير مرتبط بسيرفر حالياً، لذلك لا يمكن عرض الباقات المتاحة.";
                    return View(new List<Profile>());
                }

                int serverId = currentClient.MikroTikServerId.Value;
                profilesQuery = profilesQuery.Where(p => p.MikroTikServerId == serverId);

                if (currentClient.NetworkId.HasValue)
                {
                    int networkId = currentClient.NetworkId.Value;
                    profilesQuery = profilesQuery.Where(p =>
                        p.NetworkId == null || p.NetworkId == networkId);
                }
            }
            else
            {
                // زائر غير مسجّل: الباقات المخصصة للانضمام كعميل جديد
                profilesQuery = profilesQuery.Where(p => p.IsForNewClients);
            }

            List<Profile> profiles = await profilesQuery
                .OrderBy(p => p.DisplayOrder)
                .ThenBy(p => p.Price)
                .ToListAsync();

            ViewBag.CurrentClient = currentClient;
            ViewBag.CurrentProfileId = currentClient?.ProfileId;

            return View(profiles);
        }

        /// <summary>
        /// تفاصيل باقة معينة
        /// </summary>
        [AllowAnonymous]
        public async Task<IActionResult> PlanDetails(int id)
        {
            Profile? profile = await _context.Profiles
                .FirstOrDefaultAsync(p => p.Id == id && p.IsActive);

            if (profile == null)
            {
                TempData["Error"] = "الباقة غير موجودة";
                return RedirectToAction(nameof(AvailablePlans));
            }

            Client? currentClient = null;
            if (User.Identity?.IsAuthenticated == true)
            {
                currentClient = await GetCurrentClientAsync();
            }

            if (currentClient != null)
            {
                bool isCurrentPlan = currentClient.ProfileId == id;
                if (!isCurrentPlan && !profile.IsVisibleToSubscriber)
                {
                    TempData["Error"] = "هذه الباقة غير متاحة للمشتركين حالياً.";
                    return RedirectToAction(nameof(AvailablePlans));
                }

                if (currentClient.MikroTikServerId.HasValue &&
                    profile.MikroTikServerId != currentClient.MikroTikServerId.Value)
                {
                    TempData["Error"] = "هذه الباقة غير متاحة على السيرفر الخاص باشتراكك.";
                    return RedirectToAction(nameof(AvailablePlans));
                }
            }
            else if (!profile.IsForNewClients || !profile.IsVisibleToSubscriber)
            {
                TempData["Error"] = "الباقة غير متاحة.";
                return RedirectToAction(nameof(AvailablePlans));
            }

            ViewBag.CurrentClient = currentClient;
            ViewBag.IsCurrentPlan = currentClient?.ProfileId == id;

            return View(profile);
        }
    }
}
