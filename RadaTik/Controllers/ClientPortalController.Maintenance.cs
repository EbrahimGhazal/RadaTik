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
        #region طلبات الصيانة

        /// <summary>
        /// قائمة طلبات الصيانة للعميل
        /// </summary>
        public async Task<IActionResult> MaintenanceRequests()
        {
            Client? client = await GetCurrentClientAsync();
            if (client == null)
            {
                TempData["Error"] = "لم يتم العثور على بيانات حسابك";
                return RedirectToAction("Index", "Home");
            }

            List<MaintenanceRequest> requests = await _context.MaintenanceRequests
                .Where(m => m.ClientId == client.Id)
                .OrderByDescending(m => m.RequestDate)
                .ToListAsync();

            ViewBag.ClientName = client.Name;
            return View(requests);
        }

        /// <summary>
        /// صفحة إنشاء طلب صيانة جديد
        /// </summary>
        public async Task<IActionResult> CreateMaintenanceRequest()
        {
            Client? client = await GetCurrentClientAsync();
            if (client == null)
            {
                TempData["Error"] = "لم يتم العثور على بيانات حسابك";
                return RedirectToAction("Index", "Home");
            }

            MaintenanceRequest model = new MaintenanceRequest
            {
                ClientId = client.Id,
                ContactPhone = client.PhoneNumber,
                Address = ReceiverVisitAddressFormatter.FromClient(client)
            };

            ViewBag.AddressFromReceiver = client.Receiver != null;
            if (ReceiverVisitAddressFormatter.TryGetReceiverCoordinates(client, out double latitude, out double longitude))
            {
                ViewBag.ReceiverLatitude = latitude;
                ViewBag.ReceiverLongitude = longitude;
            }

            await PopulateAssignableEmployeesAsync(client.Id, model.AssignedToId);
            return View(model);
        }

        /// <summary>
        /// إنشاء طلب صيانة جديد
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateMaintenanceRequest(
            MaintenanceRequest model,
            string? routerPowerOn,
            string? internetLedOn,
            string? wanLedOn,
            string? neighborsOnSwitchDown)
        {
            Client? client = await GetCurrentClientAsync();
            if (client == null)
            {
                TempData["Error"] = "لم يتم العثور على بيانات حسابك";
                return RedirectToAction("Index", "Home");
            }

            // التأكد من أن الطلب للعميل الحالي
            model.ClientId = client.Id;
            model.RequestDate = DateTime.Now;
            model.Status = MaintenanceRequestStatus.Pending;
            if (string.IsNullOrWhiteSpace(model.AssignedToId))
            {
                model.AssignedToId = null;
            }

            // إزالة حقول التحقق غير المطلوبة
            ModelState.Remove("Client");
            ModelState.Remove("AssignedTo");

            if (!string.IsNullOrWhiteSpace(model.AssignedToId))
            {
                int? companyNetworkId = await _maintenanceEmployeeTasks.ResolveCompanyNetworkIdForClientAsync(client.Id);
                if (!companyNetworkId.HasValue
                    || !await _maintenanceEmployeeTasks.IsAssignableEmployeeAsync(companyNetworkId.Value, model.AssignedToId))
                {
                    ModelState.AddModelError(nameof(model.AssignedToId), "الموظف المحدد غير متاح لإسناد مهمة الصيانة.");
                    model.AssignedToId = null;
                }
            }

            if (ModelState.IsValid)
            {
                try
                {
                    DateTime duplicateSince = DateTime.Now.AddSeconds(-90);
                    bool duplicateClick = await _context.MaintenanceRequests.AnyAsync(m =>
                        m.ClientId == client.Id
                        && m.Type == model.Type
                        && m.Status == MaintenanceRequestStatus.Pending
                        && m.RequestDate >= duplicateSince
                        && m.Description == model.Description);
                    if (duplicateClick)
                    {
                        TempData["Success"] = "تم استلام طلب مشابه قبل لحظات. يمكنك متابعته من قائمة الطلبات بدل إرسال نسخة ثانية.";
                        return RedirectToAction(nameof(MaintenanceRequests));
                    }

                    if (string.IsNullOrWhiteSpace(model.Address))
                    {
                        model.Address = ReceiverVisitAddressFormatter.FromClient(client);
                    }

                    _context.MaintenanceRequests.Add(model);
                    await _context.SaveChangesAsync();

                    SubscriberFaultDiagnosisDto? diagnosis = null;
                    if (SubscriberFaultProblemTypes.IsOutage(model.Type) && client.NetworkId.HasValue)
                    {
                        try
                        {
                            using CancellationTokenSource diagnoseTimeout = new(TimeSpan.FromSeconds(6));
                            ApplicationUser? user = await _userManager.GetUserAsync(User);
                            SubscriberFaultLedAnswers led = SubscriberFaultLedAnswersParser.From(
                                routerPowerOn,
                                internetLedOn,
                                wanLedOn,
                                neighborsOnSwitchDown);
                            diagnosis = await _faultDiagnosis.DiagnoseAsync(
                                client.Id,
                                client.NetworkId.Value,
                                led,
                                user?.Id,
                                diagnoseTimeout.Token);
                            if (diagnosis.Success)
                            {
                                model.Description = SubscriberFaultDiagnosisText.AppendToDescription(
                                    model.Description,
                                    diagnosis.CauseLabel,
                                    diagnosis.Summary);
                                await _context.SaveChangesAsync();
                            }
                        }
                        catch (OperationCanceledException)
                        {
                            _logger.LogWarning("انتهت مهلة تشخيص العطل لطلب الصيانة {RequestId}", model.Id);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogWarning(ex, "تعذر تشخيص العطل تلقائياً عند إنشاء طلب صيانة للعميل {ClientId}", client.Id);
                        }
                    }

                    if (diagnosis is { Success: true, DiagnosisId: not null })
                    {
                        await _faultDiagnosis.LinkToMaintenanceRequestAsync(diagnosis.DiagnosisId.Value, model.Id);
                    }

                    await _maintenanceEmployeeTasks.EnsureTaskForAssignedMaintenanceAsync(model, assignedByUserId: null);

                    await _requestNotificationService.NotifyMaintenanceRequestSubmittedAsync(
                        model,
                        client.NetworkId,
                        client.Name,
                        client.UserName);

                    TempData["Success"] = AppMessages.OperationSuccess;
                    _logger.LogInformation($"تم إنشاء طلب صيانة جديد للعميل {client.Name} - النوع: {model.Type}");

                    return RedirectToAction(nameof(MaintenanceRequests));
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "خطأ في إنشاء طلب الصيانة");
                    ModelState.AddModelError(string.Empty, "حدث خطأ أثناء تقديم الطلب. يرجى المحاولة مرة أخرى.");
                }
            }

            ViewBag.AddressFromReceiver = client.Receiver != null;
            if (ReceiverVisitAddressFormatter.TryGetReceiverCoordinates(client, out double retryLat, out double retryLng))
            {
                ViewBag.ReceiverLatitude = retryLat;
                ViewBag.ReceiverLongitude = retryLng;
            }

            await PopulateAssignableEmployeesAsync(client.Id, model.AssignedToId);
            return View(model);
        }

        /// <summary>
        /// تفاصيل طلب صيانة
        /// </summary>
        public async Task<IActionResult> MaintenanceRequestDetails(int id)
        {
            Client? client = await GetCurrentClientAsync();
            if (client == null)
            {
                TempData["Error"] = "لم يتم العثور على بيانات حسابك";
                return RedirectToAction("Index", "Home");
            }

            MaintenanceRequest? request = await _context.MaintenanceRequests
                .Include(m => m.AssignedTo)
                .FirstOrDefaultAsync(m => m.Id == id && m.ClientId == client.Id);

            if (request == null)
            {
                TempData["Error"] = "لم يتم العثور على الطلب";
                return RedirectToAction(nameof(MaintenanceRequests));
            }

            ViewBag.FaultDiagnosis = await _faultDiagnosis.GetForMaintenanceRequestAsync(request.Id);
            return View(request);
        }

        /// <summary>
        /// إلغاء طلب صيانة
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CancelMaintenanceRequest(int id)
        {
            Client? client = await GetCurrentClientAsync();
            if (client == null)
            {
                return Json(new { success = false, message = "لم يتم العثور على بيانات حسابك" });
            }

            MaintenanceRequest? request = await _context.MaintenanceRequests
                .FirstOrDefaultAsync(m => m.Id == id && m.ClientId == client.Id);

            if (request == null)
            {
                return Json(new { success = false, message = "لم يتم العثور على الطلب" });
            }

            // يمكن إلغاء الطلب فقط إذا كان في حالة انتظار
            if (request.Status != MaintenanceRequestStatus.Pending)
            {
                return Json(new { success = false, message = "لا يمكن إلغاء الطلب في هذه الحالة" });
            }

            request.Status = MaintenanceRequestStatus.Cancelled;
            await _context.SaveChangesAsync();
            await _maintenanceEmployeeTasks.CancelLinkedOpenTaskAsync(id);

            return Json(new { success = true, message = AppMessages.OperationSuccess });
        }

        #endregion
    }
}
