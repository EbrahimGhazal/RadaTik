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
        #region طلبات تغيير السرعة

        /// <summary>
        /// قائمة طلبات تغيير السرعة للعميل
        /// </summary>
        public async Task<IActionResult> SpeedChangeRequests()
        {
            Client? client = await GetCurrentClientAsync();
            if (client == null)
            {
                TempData["Error"] = "لم يتم العثور على بيانات حسابك";
                return RedirectToAction("Index", "Home");
            }

            List<SpeedChangeRequest> requests = await _context.SpeedChangeRequests
                .Include(s => s.CurrentProfile)
                .Include(s => s.RequestedProfile)
                .Where(s => s.ClientId == client.Id)
                .OrderByDescending(s => s.RequestDate)
                .ToListAsync();

            ViewBag.ClientName = client.Name;
            ViewBag.CurrentProfile = client.Profile;
            return View(requests);
        }

        /// <summary>
        /// صفحة إنشاء طلب تغيير سرعة
        /// </summary>
        public async Task<IActionResult> CreateSpeedChangeRequest()
        {
            return RedirectToAction(nameof(AvailablePlans));
        }

        /// <summary>
        /// إنشاء طلب تغيير سرعة
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateSpeedChangeRequest(SpeedChangeRequest model)
        {
            Client? client = await GetCurrentClientAsync();
            if (client == null)
            {
                TempData["Error"] = "لم يتم العثور على بيانات حسابك";
                return RedirectToAction("Index", "Home");
            }

            // التحقق من عدم وجود طلب معلق
            bool pendingRequest = await _context.SpeedChangeRequests
                .AnyAsync(s => s.ClientId == client.Id && s.Status == SpeedChangeRequestStatus.Pending);

            if (pendingRequest)
            {
                TempData["Warning"] = "لديك طلب تغيير سرعة معلق بالفعل.";
                return RedirectToAction(nameof(AvailablePlans));
            }

            // التأكد من أن الطلب للعميل الحالي
            model.ClientId = client.Id;
            model.CurrentProfileId = client.ProfileId;
            model.RequestDate = DateTime.Now;
            model.Status = SpeedChangeRequestStatus.Pending;

            // حساب فرق السعر + التحقق أن الباقة تابعة لنفس سيرفر المشترك
            Profile? requestedProfile = await _context.Profiles.FindAsync(model.RequestedProfileId);
            if (requestedProfile == null || !requestedProfile.IsActive || !requestedProfile.IsVisibleToSubscriber)
            {
                TempData["Error"] = "الباقة المطلوبة غير موجودة أو غير متاحة للمشتركين.";
                return RedirectToAction(nameof(AvailablePlans));
            }

            if (!client.MikroTikServerId.HasValue ||
                requestedProfile.MikroTikServerId != client.MikroTikServerId.Value)
            {
                TempData["Error"] = "لا يمكن طلب باقة خارج السيرفر المرتبط باشتراكك.";
                return RedirectToAction(nameof(AvailablePlans));
            }

            if (client.NetworkId.HasValue &&
                requestedProfile.NetworkId.HasValue &&
                requestedProfile.NetworkId.Value != client.NetworkId.Value)
            {
                TempData["Error"] = "لا يمكن طلب باقة خارج شبكة اشتراكك.";
                return RedirectToAction(nameof(AvailablePlans));
            }

            if (client.Profile != null)
            {
                model.PriceDifference = requestedProfile.PriceWithVAT - client.Profile.PriceWithVAT;
            }

            // إزالة حقول التحقق غير المطلوبة
            ModelState.Remove("Client");
            ModelState.Remove("CurrentProfile");
            ModelState.Remove("RequestedProfile");

            if (ModelState.IsValid)
            {
                try
                {
                    _context.SpeedChangeRequests.Add(model);
                    await _context.SaveChangesAsync();

                    await _requestNotificationService.NotifySpeedChangeRequestSubmittedAsync(
                        model,
                        client.Name,
                        client.Profile?.Name,
                        requestedProfile?.Name,
                        client.NetworkId);

                    TempData["Success"] = AppMessages.OperationSuccess;
                    _logger.LogInformation($"تم إنشاء طلب تغيير سرعة للعميل {client.Name} - من {client.Profile?.Name} إلى {requestedProfile?.Name}");

                    return RedirectToAction(nameof(AvailablePlans));
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "خطأ في إنشاء طلب تغيير السرعة");
                    TempData["Error"] = "حدث خطأ أثناء تقديم الطلب. يرجى المحاولة مرة أخرى.";
                    return RedirectToAction(nameof(AvailablePlans));
                }
            }
            TempData["Error"] = "يرجى اختيار الباقة المطلوبة بشكل صحيح قبل إرسال الطلب.";
            return RedirectToAction(nameof(AvailablePlans));
        }

        /// <summary>
        /// تفاصيل طلب تغيير سرعة
        /// </summary>
        public async Task<IActionResult> SpeedChangeRequestDetails(int id)
        {
            Client? client = await GetCurrentClientAsync();
            if (client == null)
            {
                TempData["Error"] = "لم يتم العثور على بيانات حسابك";
                return RedirectToAction("Index", "Home");
            }

            SpeedChangeRequest? request = await _context.SpeedChangeRequests
                .Include(s => s.CurrentProfile)
                .Include(s => s.RequestedProfile)
                .Include(s => s.ProcessedBy)
                .FirstOrDefaultAsync(s => s.Id == id && s.ClientId == client.Id);

            if (request == null)
            {
                TempData["Error"] = "لم يتم العثور على الطلب";
                return RedirectToAction(nameof(SpeedChangeRequests));
            }

            return View(request);
        }

        /// <summary>
        /// إلغاء طلب تغيير سرعة
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CancelSpeedChangeRequest(int id)
        {
            Client? client = await GetCurrentClientAsync();
            if (client == null)
            {
                return Json(new { success = false, message = "لم يتم العثور على بيانات حسابك" });
            }

            SpeedChangeRequest? request = await _context.SpeedChangeRequests
                .FirstOrDefaultAsync(s => s.Id == id && s.ClientId == client.Id);

            if (request == null)
            {
                return Json(new { success = false, message = "لم يتم العثور على الطلب" });
            }

            // يمكن إلغاء الطلب فقط إذا كان في حالة انتظار
            if (request.Status != SpeedChangeRequestStatus.Pending)
            {
                return Json(new { success = false, message = "لا يمكن إلغاء الطلب في هذه الحالة" });
            }

            request.Status = SpeedChangeRequestStatus.Cancelled;
            await _context.SaveChangesAsync();

            return Json(new { success = true, message = AppMessages.OperationSuccess });
        }

        #endregion
    }
}
