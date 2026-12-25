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
        /// <summary>تجديد الاشتراك من المحفظة (المشترك يدخل ويضغط تجديد عند كفاية الرصيد)</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SelfRenewSubscription()
        {
            Client? client = await GetCurrentClientAsync();
            if (client == null)
            {
                TempData["Error"] = "لم يتم العثور على بيانات حسابك";
                return RedirectToAction(nameof(Index));
            }

            ApplicationUser? appUser = await _userManager.GetUserAsync(User);
            ClientPortalSelfRenewOutcome outcome = await _clientPortalSelfRenew.ExecuteAsync(new ClientPortalSelfRenewCommand
            {
                ClientId = client.Id,
                ActorUserId = appUser?.Id ?? string.Empty
            });

            if (outcome.Status == ClientPortalSelfRenewStatus.Success)
            {
                TempData["Success"] = outcome.Message;
            }
            else
            {
                if (outcome.Status == ClientPortalSelfRenewStatus.Error)
                {
                    _logger.LogWarning("Portal self-renew failed for client {ClientId}: {Message}", client.Id, outcome.Message);
                }

                TempData["Error"] = outcome.Message;
            }

            if (outcome.RedirectToMaintenanceInvoices)
            {
                return RedirectToAction(nameof(MaintenanceInvoices));
            }

            if (outcome.RedirectToRenewSubscription)
            {
                return RedirectToAction(nameof(RenewSubscription));
            }

            return RedirectToAction(nameof(Index));
        }

        /// <summary>صفحة طلب تغذية رصيد المحفظة</summary>
        public async Task<IActionResult> RequestTopUp()
        {
            Client? client = await GetCurrentClientAsync();
            if (client == null)
            {
                TempData["Error"] = "لم يتم العثور على بيانات حسابك";
                return RedirectToAction(nameof(Index));
            }

            int? networkId = await _portalTopUpRequests.ResolveNetworkIdAsync(client.Id);
            if (!networkId.HasValue)
            {
                TempData["Error"] = "لم يتم ربط حسابك بشبكة. يرجى التواصل مع الإدارة.";
                return RedirectToAction(nameof(Index));
            }

            ClientPortalTopUpRequestViewModel model = await _portalTopUpRequests.BuildFormAsync(client, networkId.Value);
            if (model.PaymentMethodOptions.Count == 0)
            {
                TempData["Error"] = "لا توجد طرق دفع مفعّلة في النظام. يرجى التواصل مع الإدارة.";
                return RedirectToAction(nameof(Index));
            }

            Services.Payments.IClientPaymentIntentService? smartPay =
                HttpContext.RequestServices.GetService(typeof(Services.Payments.IClientPaymentIntentService))
                    as Services.Payments.IClientPaymentIntentService;
            ViewBag.SmartPayEnabled = smartPay != null &&
                await smartPay.IsEnabledForClientNetworkAsync(networkId.Value);

            return View(model);
        }

        /// <summary>تقديم طلب تغذية رصيد من البوابة</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RequestTopUp(ClientPortalTopUpRequestViewModel model)
        {
            Client? client = await GetCurrentClientAsync();
            if (client == null)
            {
                TempData["Error"] = "لم يتم العثور على بيانات حسابك";
                return RedirectToAction(nameof(Index));
            }

            ApplicationUser? user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return RedirectToAction("Login", "Account", new { area = "" });
            }

            int? networkId = await _portalTopUpRequests.ResolveNetworkIdAsync(client.Id);
            if (!networkId.HasValue)
            {
                TempData["Error"] = "لم يتم ربط حسابك بشبكة. يرجى التواصل مع الإدارة.";
                return RedirectToAction(nameof(Index));
            }

            ModelState.Remove(nameof(model.ReceiptImage));
            if (!ModelState.IsValid)
            {
                ClientPortalTopUpRequestViewModel redisplay =
                    await _portalTopUpRequests.BuildFormAsync(client, networkId.Value);
                redisplay.RecipientTarget = model.RecipientTarget;
                redisplay.TargetCollectionPointAccountId = model.TargetCollectionPointAccountId;
                redisplay.Amount = model.Amount;
                redisplay.PaymentMethodId = model.PaymentMethodId;
                redisplay.ReferenceNumber = model.ReferenceNumber;
                redisplay.Notes = model.Notes;
                return View(redisplay);
            }

            ClientPortalTopUpSubmitOutcome outcome = await _portalTopUpRequests.SubmitAsync(
                new ClientPortalTopUpSubmitCommand
                {
                    Client = client,
                    NetworkId = networkId.Value,
                    RequestedByUserId = user.Id,
                    RecipientTarget = model.RecipientTarget,
                    TargetCollectionPointAccountId = model.TargetCollectionPointAccountId,
                    Amount = model.Amount,
                    PaymentMethodId = model.PaymentMethodId,
                    ReferenceNumber = model.ReferenceNumber,
                    Notes = model.Notes,
                    ReceiptImage = model.ReceiptImage,
                    WebRootPath = _environment.WebRootPath
                });

            if (!outcome.Success)
            {
                foreach ((string key, string message) in outcome.FieldErrors)
                {
                    ModelState.AddModelError(key, message);
                }

                if (!string.IsNullOrWhiteSpace(outcome.ErrorMessage))
                {
                    TempData["Error"] = outcome.ErrorMessage;
                }

                return View(outcome.RedisplayModel ?? model);
            }

            TempData["Success"] = AppMessages.OperationSuccess;
            return RedirectToAction(nameof(RequestTopUp));
        }

        /// <summary>صفحة تجديد الاشتراك (من المحفظة)</summary>
        public async Task<IActionResult> RenewSubscription()
        {
            Client? client = await GetCurrentClientAsync();
            if (client == null)
            {
                TempData["Error"] = "لم يتم العثور على بيانات حسابك";
                return RedirectToAction(nameof(Index));
            }

            RenewSubscriptionViewModel model = await _portalRenewalPage.BuildPageAsync(client);
            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> MaintenanceInvoices()
        {
            Client? client = await GetCurrentClientAsync();
            if (client == null)
            {
                TempData["Error"] = "لم يتم العثور على بيانات حسابك";
                return RedirectToAction(nameof(Index));
            }

            List<MaintenanceInvoice> invoices = await _context.MaintenanceInvoices
                .Where(i => i.ClientId == client.Id)
                .OrderByDescending(i => i.CreatedAt)
                .ToListAsync();

            ViewBag.ClientBalance = client.Balance;
            return View(invoices);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> PayMaintenanceInvoice(int id)
        {
            ApplicationUser? user = await _userManager.GetUserAsync(User);
            Client? client = await GetCurrentClientAsync();
            if (user == null || client == null)
            {
                TempData["Error"] = "تعذر التحقق من الحساب.";
                return RedirectToAction(nameof(Index));
            }

            MaintenanceInvoice? invoice = await _context.MaintenanceInvoices
                .AsNoTracking()
                .FirstOrDefaultAsync(i => i.Id == id && i.ClientId == client.Id);
            if (invoice == null)
            {
                TempData["Error"] = "الفاتورة غير موجودة.";
                return RedirectToAction(nameof(MaintenanceInvoices));
            }

            MaintenanceInvoicePaymentResult result = await _maintenanceBillingService.PayInvoiceFromClientWalletAsync(id, user.Id);
            if (!result.Success)
            {
                if (result.InsufficientBalance)
                {
                    TempData["Error"] =
                        $"رصيد المحفظة غير كافٍ لتسديد فاتورة الصيانة. المبلغ المطلوب: {result.RequiredAmount:N0} ل.س.";
                }
                else
                {
                    TempData["Error"] = result.ErrorMessage ?? "تعذر تسديد فاتورة الصيانة حالياً.";
                }

                return RedirectToAction(nameof(MaintenanceInvoices));
            }

            TempData["Success"] = AppMessages.OperationSuccess;
            return RedirectToAction(nameof(MaintenanceInvoices));
        }
    }
}