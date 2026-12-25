using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services.Payments.ShamCash;

namespace RadaTik.Controllers;

/// <summary>دفع تجديد عبر كود المشترك + شام كاش API (Gross-up).</summary>
[AllowAnonymous]
[Route("pay/shamcash")]
public sealed class ShamCashApiPayController(
    IShamCashApiRenewalService renewal,
    IShamCashEpayClient epay,
    IShamCashApiSettlementService settlement,
    IOptions<ShamCashEpayOptions> optionsAccessor) : Controller
{
    [HttpGet("")]
    [HttpGet("renew")]
    public IActionResult Renew(string? subscriberCode)
    {
        ViewData["Title"] = "تجديد الاشتراك عبر شام كاش";
        string code = (subscriberCode ?? string.Empty).Trim();
        return View(
            "~/Views/ShamCashApiPay/Renew.cshtml",
            new ShamCashApiPayFormModel { SubscriberCode = code });
    }

    [HttpPost("renew")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(AbuseProtectionExtensions.PublicFormPolicy)]
    public async Task<IActionResult> Renew(ShamCashApiPayFormModel model, CancellationToken ct)
    {
        ViewData["Title"] = "تجديد الاشتراك عبر شام كاش";
        if (string.IsNullOrWhiteSpace(model.SubscriberCode))
        {
            ModelState.AddModelError(nameof(model.SubscriberCode), "أدخل كود المشترك.");
            return View("~/Views/ShamCashApiPay/Renew.cshtml", model);
        }

        ShamCashApiRenewalPreview? preview =
            await renewal.PreviewBySubscriberCodeAsync(model.SubscriberCode.Trim(), ct);
        if (preview == null)
        {
            ModelState.AddModelError(
                nameof(model.SubscriberCode),
                "تعذر إكمال الطلب بهذا الكود. تحقق من الكود ثم أعد المحاولة.");
            return View("~/Views/ShamCashApiPay/Renew.cshtml", model);
        }

        ViewData["LookupOk"] = "تم التعرف على الاشتراك. راجع بنود الفاتورة ثم ادفع.";
        return View("~/Views/ShamCashApiPay/Confirm.cshtml", preview);
    }

    [HttpPost("start")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(AbuseProtectionExtensions.PublicFormPolicy)]
    public async Task<IActionResult> Start(string subscriberCode, CancellationToken ct)
    {
        ShamCashApiRenewalStartResult result = await StartInternalAsync(subscriberCode, ct);
        if (!result.Success || string.IsNullOrWhiteSpace(result.PaymentUrl))
        {
            TempData["Error"] =
                "فشل بدء الدفع: " + (result.ErrorMessage ?? "تعذر إنشاء فاتورة شام كاش.");
            return RedirectToAction(nameof(Renew));
        }

        // صفحة وسيطة فورية على رادتك — حتى لا يبقى المستخدم معلّقاً على زر «جاري إنشاء…»
        // أثناء بطء/حظر تحميل صفحة شام كاش في المتصفح.
        return RedirectToAction(nameof(Opening), new { billNo = result.BillNo });
    }

    [HttpPost("start.json")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(AbuseProtectionExtensions.PublicFormPolicy)]
    public async Task<IActionResult> StartJson(string subscriberCode, CancellationToken ct)
    {
        ShamCashApiRenewalStartResult result = await StartInternalAsync(subscriberCode, ct);
        if (!result.Success || string.IsNullOrWhiteSpace(result.PaymentUrl))
        {
            return Json(new
            {
                ok = false,
                message = "فشل بدء الدفع: " + (result.ErrorMessage ?? "تعذر إنشاء فاتورة شام كاش.")
            });
        }

        return Json(new
        {
            ok = true,
            billNo = result.BillNo,
            paymentUrl = result.PaymentUrl,
            openingUrl = Url.Action(nameof(Opening), new { billNo = result.BillNo }),
            message = "تم إنشاء فاتورة الدفع بنجاح. جاري فتح شام كاش…"
        });
    }

    [HttpGet("opening")]
    public async Task<IActionResult> Opening(string? billNo, CancellationToken ct)
    {
        ViewData["Title"] = "فتح صفحة الدفع";
        if (string.IsNullOrWhiteSpace(billNo))
        {
            TempData["Error"] = "رقم الفاتورة مفقود.";
            return RedirectToAction(nameof(Renew));
        }

        var intent = await renewal.GetIntentByBillNoAsync(billNo, ct);
        if (intent == null || string.IsNullOrWhiteSpace(intent.PaymentUrl))
        {
            TempData["Error"] = "تعذر العثور على رابط الدفع. أعد المحاولة.";
            return RedirectToAction(nameof(Renew));
        }

        return View("~/Views/ShamCashApiPay/Opening.cshtml", new ShamCashApiOpeningModel
        {
            BillNo = billNo!,
            PaymentUrl = intent.PaymentUrl!,
            ExpectedAmount = intent.ExpectedAmount,
            RenewalNet = intent.RenewalNet,
            PlatformFee = intent.PlatformFee,
            BillableMonths = intent.BillableMonths
        });
    }

    private async Task<ShamCashApiRenewalStartResult> StartInternalAsync(
        string subscriberCode,
        CancellationToken ct)
    {
        ShamCashEpayOptions options = optionsAccessor.Value;
        string callback = BuildAbsolute(options.CallbackPath);
        string redirect = BuildAbsolute(options.RedirectPath);

        return await renewal.StartRenewalPaymentAsync(
            subscriberCode,
            callback,
            redirect,
            User?.Identity?.IsAuthenticated == true
                ? User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                : null,
            ct);
    }

    [HttpGet("return")]
    public async Task<IActionResult> Return(string? billNo, CancellationToken ct)
    {
        ViewData["Title"] = "نتيجة الدفع";
        ShamCashApiPayReturnModel vm = new() { BillNo = billNo };

        if (string.IsNullOrWhiteSpace(billNo))
        {
            ApplyOutcome(
                vm,
                ShamCashPayOutcome.Pending,
                "بانتظار التأكيد",
                "تمت العودة من شام كاش دون رقم فاتورة. إن كنت قد دفعت، انتظر لحظات أو أعد المحاولة من صفحة التجديد.");
            return View("~/Views/ShamCashApiPay/Return.cshtml", vm);
        }

        ClientPaymentIntent? intent = await renewal.GetIntentByBillNoAsync(billNo, ct);
        if (intent == null)
        {
            ApplyOutcome(
                vm,
                ShamCashPayOutcome.Failed,
                "فشل التعرف على العملية",
                "لم يُعثر على طلب دفع بهذا الرقم. لا تُعد الدفع إلا بعد التأكد من الإدارة.");
            return View("~/Views/ShamCashApiPay/Return.cshtml", vm);
        }

        FillAmounts(vm, intent);

        if (intent.Status != ClientPaymentIntentStatus.Settled &&
            optionsAccessor.Value.IsConfigured)
        {
            try
            {
                ShamCashBill bill = await epay.GetBillAsync(billNo, ct);
                if (bill.StatusId == ShamCashEpayApiContract.BillStatus.Paid)
                {
                    await settlement.SettlePaidAsync(bill.BillNo, bill.TranId, null, ct);
                    intent = await renewal.GetIntentByBillNoAsync(billNo, ct) ?? intent;
                    FillAmounts(vm, intent);
                }
                else if (bill.StatusId == ShamCashEpayApiContract.BillStatus.Expired)
                {
                    await settlement.MarkExpiredAsync(bill.BillNo, null, ct);
                    intent = await renewal.GetIntentByBillNoAsync(billNo, ct) ?? intent;
                    FillAmounts(vm, intent);
                }
            }
            catch (ShamCashEpayException)
            {
                vm.ProviderNote = "تعذر الاستعلام اللحظي من شام كاش. أعد المحاولة بعد لحظات.";
            }
        }

        switch (intent.Status)
        {
            case ClientPaymentIntentStatus.Settled:
                ApplyOutcome(
                    vm,
                    ShamCashPayOutcome.Success,
                    "نجحت العملية",
                    "تم تأكيد الدفع بنجاح. جرى تجديد الاشتراك وتوزيع المبالغ (صافي الشركة + عمولة المنصة).");
                break;
            case ClientPaymentIntentStatus.Expired:
                ApplyOutcome(
                    vm,
                    ShamCashPayOutcome.Failed,
                    "فشلت / انتهت العملية",
                    "انتهت صلاحية فاتورة شام كاش دون دفع ناجح. يمكنك بدء عملية جديدة.");
                vm.CanRetry = true;
                break;
            case ClientPaymentIntentStatus.Rejected:
            case ClientPaymentIntentStatus.Cancelled:
                ApplyOutcome(
                    vm,
                    ShamCashPayOutcome.Failed,
                    "فشلت العملية",
                    "لم تُعتمد الدفعة. يمكنك بدء عملية جديدة أو مراجعة الإدارة.");
                vm.CanRetry = true;
                break;
            default:
                ApplyOutcome(
                    vm,
                    ShamCashPayOutcome.Pending,
                    "بانتظار التأكيد",
                    "لم يصل تأكيد شام كاش بعد. إن كنت قد أتممت الدفع لا تدفع مرة أخرى — ستتحدث هذه الصفحة تلقائياً.");
                vm.AutoRefreshSeconds = 2;
                break;
        }

        return View("~/Views/ShamCashApiPay/Return.cshtml", vm);
    }

    [HttpGet("status")]
    public async Task<IActionResult> Status(
        string? billNo,
        bool reconcile = false,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(billNo))
        {
            return Json(new { ok = false, outcome = "failed", message = "رقم الفاتورة مفقود." });
        }

        ClientPaymentIntent? intent = await renewal.GetIntentByBillNoAsync(billNo, ct);
        if (intent == null)
        {
            return Json(new { ok = false, outcome = "failed", message = "الطلب غير موجود." });
        }

        // الاستعلام الخارجي لشام كاش ثقيل — فقط عند الطلب الصريح أو إن لم يُسوَّ بعد محلياً بعد العودة
        bool needsProvider =
            reconcile &&
            intent.Status is ClientPaymentIntentStatus.PendingCheckout
                or ClientPaymentIntentStatus.AwaitingReview &&
            optionsAccessor.Value.IsConfigured;

        if (needsProvider)
        {
            try
            {
                ShamCashBill bill = await epay.GetBillAsync(billNo, ct);
                if (bill.StatusId == ShamCashEpayApiContract.BillStatus.Paid)
                {
                    await settlement.SettlePaidAsync(bill.BillNo, bill.TranId, null, ct);
                    intent = await renewal.GetIntentByBillNoAsync(billNo, ct) ?? intent;
                }
                else if (bill.StatusId == ShamCashEpayApiContract.BillStatus.Expired)
                {
                    await settlement.MarkExpiredAsync(bill.BillNo, null, ct);
                    intent = await renewal.GetIntentByBillNoAsync(billNo, ct) ?? intent;
                }
            }
            catch (ShamCashEpayException)
            {
                // keep polling local status; webhook may still arrive
            }
        }

        string outcome = intent.Status switch
        {
            ClientPaymentIntentStatus.Settled => "success",
            ClientPaymentIntentStatus.Expired or ClientPaymentIntentStatus.Rejected
                or ClientPaymentIntentStatus.Cancelled => "failed",
            _ => "pending"
        };

        string message = outcome switch
        {
            "success" => "نجحت العملية: تم تأكيد الدفع وتجديد الاشتراك.",
            "failed" => "فشلت العملية أو انتهت صلاحية الفاتورة.",
            _ => "بانتظار تأكيد شام كاش…"
        };

        return Json(new
        {
            ok = true,
            outcome,
            status = intent.Status.ToString(),
            message,
            cycles = intent.CyclesApplied,
            newExpiration = intent.NewExpirationDate
        });
    }

    private static void FillAmounts(ShamCashApiPayReturnModel vm, ClientPaymentIntent intent)
    {
        vm.IntentId = intent.Id;
        vm.Status = intent.Status.ToString();
        vm.ExpectedAmount = intent.ExpectedAmount;
        vm.RenewalNet = intent.RenewalNet;
        vm.PlatformFee = intent.PlatformFee;
        vm.CyclesApplied = intent.CyclesApplied;
        vm.NewExpirationDate = intent.NewExpirationDate;
    }

    private static void ApplyOutcome(
        ShamCashApiPayReturnModel vm,
        ShamCashPayOutcome outcome,
        string title,
        string message)
    {
        vm.Outcome = outcome;
        vm.TitleArabic = title;
        vm.Message = message;
        vm.AlertCss = outcome switch
        {
            ShamCashPayOutcome.Success => "alert-success",
            ShamCashPayOutcome.Failed => "alert-danger",
            _ => "alert-warning"
        };
    }

    private string BuildAbsolute(string path)
    {
        string p = string.IsNullOrWhiteSpace(path) ? "/" : path.Trim();
        if (!p.StartsWith('/'))
        {
            p = "/" + p;
        }

        return $"{Request.Scheme}://{Request.Host}{p}";
    }
}

public enum ShamCashPayOutcome
{
    Success = 1,
    Failed = 2,
    Pending = 3
}

public sealed class ShamCashApiPayFormModel
{
    public string SubscriberCode { get; set; } = string.Empty;
}

public sealed class ShamCashApiOpeningModel
{
    public required string BillNo { get; init; }
    public required string PaymentUrl { get; init; }
    public decimal ExpectedAmount { get; init; }
    public decimal? RenewalNet { get; init; }
    public decimal? PlatformFee { get; init; }
    public int? BillableMonths { get; init; }
}

public sealed class ShamCashApiPayReturnModel
{
    public string? BillNo { get; set; }
    public int? IntentId { get; set; }
    public string? Status { get; set; }
    public decimal? ExpectedAmount { get; set; }
    public decimal? RenewalNet { get; set; }
    public decimal? PlatformFee { get; set; }
    public int CyclesApplied { get; set; }
    public DateTime? NewExpirationDate { get; set; }
    public string Message { get; set; } = string.Empty;
    public string TitleArabic { get; set; } = "نتيجة الدفع";
    public ShamCashPayOutcome Outcome { get; set; } = ShamCashPayOutcome.Pending;
    public string AlertCss { get; set; } = "alert-warning";
    public bool CanRetry { get; set; }
    public int? AutoRefreshSeconds { get; set; }
    public string? ProviderNote { get; set; }
}
