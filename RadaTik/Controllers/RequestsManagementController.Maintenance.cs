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
        /// إتمام طلب صيانة
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequirePermission("MaintenanceRequests.Manage")]
        public async Task<IActionResult> CompleteMaintenanceRequest(
            int id,
            string? faultExplanation,
            string? fixExplanation,
            string? technicianNotes,
            List<MaintenanceType>? selectedMaintenanceTypes,
            decimal? transportFeeOverride)
        {
            MaintenanceRequest? request = await _context.MaintenanceRequests.FindAsync(id);
            if (request == null)
            {
                TempData["Error"] = AppMessages.RequestNotFound;
                return RedirectToRequestsAction(nameof(MaintenanceRequests));
            }

            ApplicationUser? currentUser = await _userManager.GetUserAsync(User);

            string fault = string.IsNullOrWhiteSpace(faultExplanation) ? request.Description : faultExplanation.Trim();
            if (string.IsNullOrWhiteSpace(fault))
            {
                TempData["Error"] = "يرجى توضيح العطل قبل الإتمام.";
                return RedirectToRequestsAction(nameof(MaintenanceRequestDetails), new { id });
            }

            string fix = string.IsNullOrWhiteSpace(fixExplanation)
                ? "تم الإصلاح وفق العناصر المحددة."
                : fixExplanation.Trim();
            if (!string.IsNullOrWhiteSpace(technicianNotes))
            {
                fix = $"{fix}\n\nملاحظات الفني: {technicianNotes.Trim()}";
            }

            List<MaintenanceType> selectedTypes = (selectedMaintenanceTypes ?? [])
                .Distinct()
                .ToList();
            if (selectedTypes.Count == 0)
            {
                TempData["Error"] = "يرجى اختيار عنصر صيانة واحد على الأقل قبل إتمام الطلب.";
                return RedirectToRequestsAction(nameof(MaintenanceRequestDetails), new { id });
            }

            request.Status = MaintenanceRequestStatus.Completed;
            request.CompletedDate = DateTime.Now;
            request.TechnicianNotes = technicianNotes;
            request.ProcessedById = currentUser?.Id;

            await _context.SaveChangesAsync();

            try
            {
                await _faultDiagnosis.ConfirmFromMaintenanceAsync(id, selectedTypes, currentUser?.Id);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "تعذر حفظ تأكيد سبب العطل لطلب الصيانة {RequestId}", id);
            }

            MaintenanceInvoiceIssueResult invoiceResult = await _maintenanceBillingService.IssueInvoiceForCompletedRequestAsync(
                request.Id,
                currentUser?.Id ?? string.Empty,
                fault,
                fix,
                selectedTypes,
                transportFeeOverride);
            if (!invoiceResult.Success)
            {
                TempData["Error"] = invoiceResult.ErrorMessage ?? "تم إتمام الصيانة لكن تعذر إصدار الفاتورة.";
                return RedirectToRequestsAction(nameof(MaintenanceRequestDetails), new { id });
            }

            TempData["Success"] = AppMessages.OperationSuccess;
            _logger.LogInformation($"تم إتمام طلب الصيانة #{id} بواسطة {currentUser?.UserName}");

            return RedirectToRequestsAction(nameof(MaintenanceRequestDetails), new { id });
        }

        /// <summary>
        /// رفض طلب صيانة
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequirePermission("MaintenanceRequests.Manage")]
        public async Task<IActionResult> RejectMaintenanceRequest(int id, string rejectionReason)
        {
            MaintenanceRequest? request = await _context.MaintenanceRequests.FindAsync(id);
            if (request == null)
            {
                TempData["Error"] = AppMessages.RequestNotFound;
                return RedirectToRequestsAction(nameof(MaintenanceRequests));
            }

            if (string.IsNullOrWhiteSpace(rejectionReason))
            {
                TempData["Error"] = AppMessages.MustSpecifyRejectionReason;
                return RedirectToRequestsAction(nameof(MaintenanceRequestDetails), new { id });
            }

            ApplicationUser? currentUser = await _userManager.GetUserAsync(User);

            request.Status = MaintenanceRequestStatus.Rejected;
            request.RejectionReason = rejectionReason;
            request.ProcessedById = currentUser?.Id;

            await _context.SaveChangesAsync();
            await _maintenanceEmployeeTasks.CancelLinkedOpenTaskAsync(id);

            TempData["Success"] = AppMessages.OperationSuccess;
            _logger.LogInformation($"تم رفض طلب الصيانة #{id} بواسطة {currentUser?.UserName}");

            return RedirectToRequestsAction(nameof(MaintenanceRequests));
        }

        /// <summary>
        /// حفظ أو تعديل موعد زيارة الصيانة (يظهر في لوحة الموظف على حسب اليوم).
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequirePermission("MaintenanceRequests.Manage")]
        public async Task<IActionResult> SetMaintenanceScheduledVisitDate(int id, DateTime? scheduledVisitDate)
        {
            MaintenanceRequest? request = await _context.MaintenanceRequests
                .Include(m => m.Client)
                .FirstOrDefaultAsync(m => m.Id == id);
            if (request?.Client == null)
            {
                TempData["Error"] = AppMessages.RequestNotFound;
                return RedirectToRequestsAction(nameof(MaintenanceRequests));
            }

            ApplicationUser? currentUser = await _userManager.GetUserAsync(User);
            int? networkId = NetworkHelper.GetCurrentNetworkId(HttpContext, _context, currentUser);
            if (!networkId.HasValue || request.Client.NetworkId != networkId.Value)
            {
                TempData["Error"] = "لا يمكن تعديل هذا الطلب في الشبكة الحالية.";
                return RedirectToRequestsAction(nameof(MaintenanceRequests));
            }

            request.ScheduledVisitDate = scheduledVisitDate;
            await _context.SaveChangesAsync();

            TempData["Success"] = AppMessages.OperationSuccess;
            return RedirectToRequestsAction(nameof(MaintenanceRequestDetails), new { id });
        }

        private async Task<List<PricedMaintenanceOptionViewModel>> LoadPricedMaintenanceOptionsAsync(MaintenanceRequest request)
        {
            if (request.ClientId <= 0)
            {
                return [];
            }

            int? clientNetworkId = await _context.Clients
                .AsNoTracking()
                .Where(c => c.Id == request.ClientId)
                .Select(c => c.NetworkId)
                .FirstOrDefaultAsync();
            if (!clientNetworkId.HasValue)
            {
                return [];
            }
            return await _maintenancePricingService.LoadPricedSolutionOptionsAsync(clientNetworkId.Value);
        }

        private async Task<decimal> LoadMaintenanceTransportFeeAsync(MaintenanceRequest request)
        {
            if (request.ClientId <= 0)
            {
                return 0m;
            }

            int? clientNetworkId = await _context.Clients
                .AsNoTracking()
                .Where(c => c.Id == request.ClientId)
                .Select(c => c.NetworkId)
                .FirstOrDefaultAsync();
            if (!clientNetworkId.HasValue)
            {
                return 0m;
            }

            NetworkIdParentSnapshot? net = await _context.Networks
                .AsNoTracking()
                .Where(n => n.Id == clientNetworkId.Value)
                .Select(n => new NetworkIdParentSnapshot(n.Id, n.ParentNetworkId))
                .FirstOrDefaultAsync();
            if (net == null)
            {
                return 0m;
            }

            int companyNetworkId = net.ParentNetworkId ?? net.Id;

            FeaturePricing? transport = await _context.FeaturePricings
                .AsNoTracking()
                .Where(p =>
                    p.IsActive &&
                    p.FeatureKey == FeatureKeys.MaintenanceTransportFee &&
                    p.BillingPeriod == PricingBillingPeriod.OneTime)
                .OrderByDescending(p => p.Id)
                .FirstOrDefaultAsync();

            return transport?.AmountSYP ?? 0m;
        }

        private async Task<MaintenanceCommissionPreview> LoadMaintenanceCommissionPreviewAsync(MaintenanceRequest request)
        {
            if (request.ClientId <= 0)
            {
                return new MaintenanceCommissionPreview(MaintenanceCommissionMode.Fixed, 0m);
            }

            int? clientNetworkId = await _context.Clients
                .AsNoTracking()
                .Where(c => c.Id == request.ClientId)
                .Select(c => c.NetworkId)
                .FirstOrDefaultAsync();
            if (!clientNetworkId.HasValue)
            {
                return new MaintenanceCommissionPreview(MaintenanceCommissionMode.Fixed, 0m);
            }

            NetworkIdParentSnapshot? net = await _context.Networks
                .AsNoTracking()
                .Where(n => n.Id == clientNetworkId.Value)
                .Select(n => new NetworkIdParentSnapshot(n.Id, n.ParentNetworkId))
                .FirstOrDefaultAsync();
            if (net == null)
            {
                return new MaintenanceCommissionPreview(MaintenanceCommissionMode.Fixed, 0m);
            }

            FeaturePricing? pricing = await _context.FeaturePricings
                .AsNoTracking()
                .Where(p =>
                    p.IsActive &&
                    p.FeatureKey == FeatureKeys.MaintenanceCommission &&
                    p.BillingPeriod == PricingBillingPeriod.OneTime)
                .OrderByDescending(p => p.Id)
                .FirstOrDefaultAsync();
            if (pricing == null)
            {
                return new MaintenanceCommissionPreview(MaintenanceCommissionMode.Fixed, 0m);
            }

            MaintenanceCommissionMode mode = pricing.ChargeUnit == PricingChargeUnit.PercentOfCollectedAmount
                ? MaintenanceCommissionMode.Percent
                : MaintenanceCommissionMode.Fixed;

            return new MaintenanceCommissionPreview(mode, pricing.AmountSYP);
        }

        private sealed record MaintenanceCommissionPreview(MaintenanceCommissionMode Mode, decimal Value);

        /// <summary>
        /// قائمة طلبات تغيير السرعة
        /// </summary>
        public async Task<IActionResult> SpeedChangeRequests(string? status = null)
        {
            int? networkId = await ResolveCurrentNetworkIdAsync();
            IQueryable<SpeedChangeRequest> query = ScopeSpeedChanges(_context.SpeedChangeRequests, networkId)
                .Include(s => s.Client)
                .Include(s => s.CurrentProfile)
                .Include(s => s.RequestedProfile)
                .Include(s => s.ProcessedBy)
                .AsQueryable();

            // تصفية حسب الحالة
            if (!string.IsNullOrEmpty(status))
            {
                if (Enum.TryParse<SpeedChangeRequestStatus>(status, out SpeedChangeRequestStatus statusEnum))
                {
                    query = query.Where(s => s.Status == statusEnum);
                }
            }

            List<SpeedChangeRequest> requests = await query
                .OrderByDescending(s => s.RequestDate)
                .ToListAsync();

            ViewBag.CurrentStatus = status;
            return View(requests);
        }

        /// <summary>
        /// تفاصيل طلب تغيير سرعة
        /// </summary>
        public async Task<IActionResult> SpeedChangeRequestDetails(int id)
        {
            SpeedChangeRequest? request = await _context.SpeedChangeRequests
                .Include(s => s.Client)
                    .ThenInclude(c => c!.MikroTikServer)
                .Include(s => s.CurrentProfile)
                .Include(s => s.RequestedProfile)
                .Include(s => s.ProcessedBy)
                .Include(s => s.ImplementedBy)
                .FirstOrDefaultAsync(s => s.Id == id);

            if (request == null)
            {
                TempData["Error"] = AppMessages.RequestNotFound;
                return RedirectToRequestsAction(nameof(SpeedChangeRequests));
            }

            return View(request);
        }

        /// <summary>
        /// الموافقة على طلب تغيير سرعة
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ApproveSpeedChangeRequest(int id, string? adminNotes)
        {
            if (!await CanApproveOrRejectSpeedChangeAsync())
            {
                TempData["Error"] = "ليس لديك صلاحية الموافقة على طلبات تغيير السرعة";
                return RedirectToRequestsAction(nameof(SpeedChangeRequestDetails), new { id });
            }

            SpeedChangeRequest? request = await _context.SpeedChangeRequests.FindAsync(id);
            if (request == null)
            {
                TempData["Error"] = AppMessages.RequestNotFound;
                return RedirectToRequestsAction(nameof(SpeedChangeRequests));
            }

            ApplicationUser? currentUser = await _userManager.GetUserAsync(User);

            request.Status = SpeedChangeRequestStatus.Approved;
            request.ProcessedDate = DateTime.Now;
            request.ProcessedById = currentUser?.Id;
            request.AdminNotes = adminNotes;

            await _context.SaveChangesAsync();

            TempData["Success"] = AppMessages.OperationSuccess;
            _logger.LogInformation($"تمت الموافقة على طلب تغيير السرعة #{id} بواسطة {currentUser?.UserName}");

            return RedirectToRequestsAction(nameof(SpeedChangeRequestDetails), new { id });
        }
    }
}
