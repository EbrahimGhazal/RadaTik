using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RadaTik.Constants;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services;
using RadaTik.Services.Clients;
using RadaTik.Services.MaintenancePricing;
using RadaTik.Services.MikroTik;
using RadaTik.ViewModels.Maintenance;

namespace RadaTik.Controllers
{

    public partial class RequestsManagementController
    {

        /// <summary>
        /// تنفيذ تغيير السرعة
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ImplementSpeedChange(int id)
        {
            if (!await CanImplementSpeedChangeAsync())
            {
                TempData["Error"] = "ليس لديك صلاحية تنفيذ تغيير السرعة";
                return RedirectToRequestsAction(nameof(SpeedChangeRequestDetails), new { id });
            }

            SpeedChangeRequest? request = await _context.SpeedChangeRequests
                .Include(s => s.Client)
                .Include(s => s.RequestedProfile)
                .FirstOrDefaultAsync(s => s.Id == id);

            if (request == null)
            {
                TempData["Error"] = AppMessages.RequestNotFound;
                return RedirectToRequestsAction(nameof(SpeedChangeRequests));
            }

            if (request.Status != SpeedChangeRequestStatus.Approved)
            {
                TempData["Error"] = "يجب الموافقة على الطلب قبل التنفيذ";
                return RedirectToRequestsAction(nameof(SpeedChangeRequestDetails), new { id });
            }

            ApplicationUser? currentUser = await _userManager.GetUserAsync(User);

            try
            {
                // تحديث البروفايل في قاعدة البيانات
                Client? client = request.Client;
                if (client != null)
                {
                    int oldProfileId = client.ProfileId;
                    client.ProfileId = request.RequestedProfileId;
                    client.ProfileName = request.RequestedProfile?.Name;
                    client.LastUpdated = DateTime.Now;

                    // تحديث في المايكروتك
                    if (client.MikroTikServerId.HasValue)
                    {
                        await _mikroTikService.UpdatePPPoEUser(client);
                    }

                    _context.Update(client);
                }

                // تحديث حالة الطلب
                request.Status = SpeedChangeRequestStatus.Implemented;
                request.ImplementedDate = DateTime.Now;
                request.ImplementedById = currentUser?.Id;

                await _context.SaveChangesAsync();

                TempData["Success"] = AppMessages.OperationSuccess;
                _logger.LogInformation($"تم تنفيذ تغيير السرعة للعميل {client?.Name} بواسطة {currentUser?.UserName}");
            }
            catch (Exception ex)
            {
                TempData["Error"] = $"❌ خطأ في تنفيذ التغيير: {ex.Message}";
                _logger.LogError(ex, $"خطأ في تنفيذ تغيير السرعة #{id}");
                return RedirectToRequestsAction(nameof(SpeedChangeRequestDetails), new { id });
            }

            return RedirectToRequestsAction(nameof(SpeedChangeRequests));
        }

        /// <summary>
        /// رفض طلب تغيير سرعة
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RejectSpeedChangeRequest(int id, string rejectionReason)
        {
            if (!await CanApproveOrRejectSpeedChangeAsync())
            {
                TempData["Error"] = "ليس لديك صلاحية رفض طلبات تغيير السرعة";
                return RedirectToRequestsAction(nameof(SpeedChangeRequestDetails), new { id });
            }

            SpeedChangeRequest? request = await _context.SpeedChangeRequests.FindAsync(id);
            if (request == null)
            {
                TempData["Error"] = AppMessages.RequestNotFound;
                return RedirectToRequestsAction(nameof(SpeedChangeRequests));
            }

            if (string.IsNullOrWhiteSpace(rejectionReason))
            {
                TempData["Error"] = AppMessages.MustSpecifyRejectionReason;
                return RedirectToRequestsAction(nameof(SpeedChangeRequestDetails), new { id });
            }

            ApplicationUser? currentUser = await _userManager.GetUserAsync(User);

            request.Status = SpeedChangeRequestStatus.Rejected;
            request.ProcessedDate = DateTime.Now;
            request.ProcessedById = currentUser?.Id;
            request.RejectionReason = rejectionReason;

            await _context.SaveChangesAsync();

            TempData["Success"] = AppMessages.OperationSuccess;
            _logger.LogInformation($"تم رفض طلب تغيير السرعة #{id} بواسطة {currentUser?.UserName}");

            return RedirectToRequestsAction(nameof(SpeedChangeRequests));
        }
    }
}
