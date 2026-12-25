using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using RadaTik.Models;
using RadaTik.Services;
using RadaTik.Services.Payments;
using RadaTik.Services.Payments.ShamCash;

namespace RadaTik.Controllers;

public partial class ClientPortalController
{
    /// <summary>
    /// دفع إلكتروني عبر شام كاش API للمشترك الحالي (فاتورة ديناميكية + تسوية تلقائية).
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> ShamCashElectronicPay(
        [FromServices] IShamCashApiRenewalService renewal,
        [FromServices] IClientPaymentIntentService smartPay,
        [FromServices] ISmartPaySettingsService smartPaySettings,
        [FromServices] IOptions<ShamCashEpayOptions> epayOptions,
        CancellationToken ct)
    {
        Client? client = await GetCurrentClientAsync();
        if (client == null)
        {
            TempData["Error"] = "لم يتم العثور على بيانات حسابك";
            return RedirectToAction(nameof(Index));
        }

        if (client.NetworkId is not int networkId)
        {
            TempData["Error"] = "لم يتم ربط حسابك بشبكة. يرجى التواصل مع الإدارة.";
            return RedirectToAction(nameof(RenewSubscription));
        }

        if (!await smartPay.IsEnabledForClientNetworkAsync(networkId, ct))
        {
            TempData["Error"] = "دفع شام كاش غير مفعّل حالياً. تواصل مع الشركة لتفعيله.";
            return RedirectToAction(nameof(RenewSubscription));
        }

        if (!epayOptions.Value.IsConfigured)
        {
            TempData["Error"] =
                "الدفع الإلكتروني عبر شام كاش غير مهيأ حالياً. يمكنك استخدام التحويل اليدوي.";
            return RedirectToAction(nameof(SmartPay));
        }

        RenewalBlockResult guard = await _clientRenewalGuardService.CheckBlockingInvoicesAsync(client.Id, ct);
        if (!guard.CanRenew)
        {
            TempData["Error"] =
                "لا يمكن بدء الدفع قبل تسديد فواتير الصيانة المستحقة.";
            return RedirectToAction(nameof(MaintenanceInvoices));
        }

        int? companyId = await smartPaySettings.ResolveCompanyNetworkIdAsync(networkId, ct);
        if (!companyId.HasValue)
        {
            TempData["Error"] = "تعذر تحديد شركة الحساب.";
            return RedirectToAction(nameof(RenewSubscription));
        }

        if (!ShamCashMerchantModel.IsCompanyAllowedOnMerchantAccount(epayOptions.Value, companyId.Value))
        {
            TempData["Error"] =
                "التحصيل الإلكتروني لهذه الشركة غير مسموح في الإعداد الحالي.";
            return RedirectToAction(nameof(RenewSubscription));
        }

        string code = SmartPaySubscriberCode.Build(companyId.Value, client.PhoneNumber, client.Id);
        ShamCashApiRenewalPreview? preview = await renewal.PreviewBySubscriberCodeAsync(code, ct);
        if (preview == null || preview.Invoice.Total <= 0m)
        {
            TempData["Error"] = "تعذر بناء فاتورة التجديد الإلكترونية. تواصل مع الإدارة.";
            return RedirectToAction(nameof(RenewSubscription));
        }

        // مسار عام موحّد للفاتورة (نفس محرك الأشهر/العمولة/التسوية)
        return Redirect($"/pay/shamcash/renew?subscriberCode={Uri.EscapeDataString(code)}");
    }
}
