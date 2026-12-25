using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using RadaTik.Models;
using RadaTik.Services.Payments;

namespace RadaTik.Controllers;

public partial class ClientPortalController
{
    [HttpGet]
    public async Task<IActionResult> SmartPay([FromServices] IClientPaymentIntentService smartPay)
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

        if (!await smartPay.IsEnabledForClientNetworkAsync(networkId.Value))
        {
            TempData["Error"] = "دفع شام كاش غير مفعّل حالياً. تواصل مع الشركة لتفعيله.";
            return RedirectToAction(nameof(RequestTopUp));
        }

        SmartPayCheckoutViewModel model = await smartPay.BuildCheckoutFormAsync(client, networkId.Value);
        ViewData["Title"] = "دفع شام كاش";
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SmartPay(
        SmartPayCheckoutViewModel model,
        [FromServices] IClientPaymentIntentService smartPay)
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

        SmartPayFlow flow = model.Flow == SmartPayFlow.WalletTopUp
            ? SmartPayFlow.WalletTopUp
            : SmartPayFlow.Subscription;
        decimal amount = flow == SmartPayFlow.WalletTopUp
            ? model.WalletTopUpAmount
            : model.Amount;

        SmartPayServiceResult result = await smartPay.CreateIntentAsync(new CreateSmartPayIntentCommand
        {
            Client = client,
            NetworkId = networkId.Value,
            CreatedByUserId = user.Id,
            Amount = amount,
            Flow = flow,
            RecipientTarget = model.RecipientTarget,
            TargetCollectionPointAccountId = model.TargetCollectionPointAccountId
        });

        if (!result.Success || !result.IntentId.HasValue)
        {
            foreach ((string key, string message) in result.FieldErrors)
            {
                ModelState.AddModelError(key, message);
            }

            if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
            {
                TempData["Error"] = result.ErrorMessage;
            }

            SmartPayCheckoutViewModel redisplay = result.Redisplay
                ?? await smartPay.BuildCheckoutFormAsync(client, networkId.Value);
            redisplay.Flow = flow;
            redisplay.RecipientTarget = model.RecipientTarget;
            redisplay.TargetCollectionPointAccountId = model.TargetCollectionPointAccountId;
            if (flow == SmartPayFlow.WalletTopUp)
            {
                redisplay.WalletTopUpAmount = model.WalletTopUpAmount;
            }

            ViewData["Title"] = "دفع شام كاش";
            return View(redisplay);
        }

        return RedirectToAction(nameof(SmartPayDetails), new { id = result.IntentId.Value });
    }

    [HttpGet]
    public async Task<IActionResult> SmartPayDetails(
        int id,
        [FromServices] IClientPaymentIntentService smartPay)
    {
        Client? client = await GetCurrentClientAsync();
        if (client == null)
        {
            TempData["Error"] = "لم يتم العثور على بيانات حسابك";
            return RedirectToAction(nameof(Index));
        }

        SmartPayIntentDetailsViewModel? details =
            await smartPay.GetDetailsForClientAsync(id, client.Id);
        if (details == null)
        {
            TempData["Error"] = "طلب الدفع غير موجود.";
            return RedirectToAction(nameof(SmartPay));
        }

        ViewData["Title"] = $"دفع {details.PublicCode}";
        return View(details);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SmartPaySubmitProof(
        int id,
        string providerTxnId,
        string? payerNote,
        IFormFile? receiptImage,
        [FromServices] IClientPaymentIntentService smartPay)
    {
        Client? client = await GetCurrentClientAsync();
        if (client == null)
        {
            TempData["Error"] = "لم يتم العثور على بيانات حسابك";
            return RedirectToAction(nameof(Index));
        }

        SmartPayServiceResult result = await smartPay.SubmitProofAsync(new SubmitSmartPayProofCommand
        {
            IntentId = id,
            ClientId = client.Id,
            ProviderTxnId = providerTxnId ?? string.Empty,
            PayerNote = payerNote,
            ReceiptImage = receiptImage,
            WebRootPath = _environment.WebRootPath
        });

        if (!result.Success)
        {
            foreach ((string key, string message) in result.FieldErrors)
            {
                TempData["Error"] = message;
                break;
            }

            if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
            {
                TempData["Error"] = result.ErrorMessage;
            }

            return RedirectToAction(nameof(SmartPayDetails), new { id });
        }

        TempData["Success"] = "تم إرسال الإثبات. سيتم المراجعة قريباً وإعلامك بالنتيجة.";
        return RedirectToAction(nameof(SmartPayDetails), new { id });
    }
}
