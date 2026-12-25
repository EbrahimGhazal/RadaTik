using RadaTik.Models;
using RadaTik.Services.Payments.ShamCash;

namespace RadaTik.Services.Payments.Channels;

/// <summary>قناة شام كاش عبر Electronic Payment API (Staging أولاً).</summary>
public sealed class ShamCashApiPaymentChannel : IPaymentChannel
{
    public const string ChannelKey = "ShamCashApi";

    public string Key => ChannelKey;

    public ClientPaymentProvider Provider => ClientPaymentProvider.ShamCash;

    public bool Supports(PaymentIntentKind kind) =>
        kind is PaymentIntentKind.SubscriptionRenewal;

    public PaymentChannelCheckout BuildCheckout(PaymentChannelCheckoutRequest request)
    {
        ClientPaymentIntent intent = request.Intent;
        decimal net = intent.RenewalNet ?? intent.ExpectedAmount;
        decimal fee = intent.PlatformFee ?? 0m;
        string paymentLink = string.IsNullOrWhiteSpace(intent.PaymentUrl)
            ? "سيظهر رابط الدفع بعد إنشاء الفاتورة."
            : $"<a class=\"btn btn-primary\" href=\"{System.Net.WebUtility.HtmlEncode(intent.PaymentUrl)}\" rel=\"noopener\">ادفع عبر شام كاش</a>";

        string html =
            $"""
             <div class="mb-2">
               <div>قيمة تجديد الاشتراك: <strong>{net:N0}</strong> ل.س</div>
               <div>عمولة منصة رادتك: <strong>{fee:N0}</strong> ل.س</div>
               <div>الإجمالي للدفع: <strong>{intent.ExpectedAmount:N0}</strong> ل.س</div>
               <p class="small text-muted mb-2">{ShamCashMerchantModel.SubscriberDisclosureArabic}</p>
               {paymentLink}
             </div>
             """;

        return new PaymentChannelCheckout
        {
            InstructionsHtml = html,
            QrCodePath = null
        };
    }

    public PaymentChannelProofValidation ValidateProof(PaymentChannelProofRequest request) =>
        PaymentChannelProofValidation.Fail(
            "قناة شام كاش API تعتمد تأكيد المزود الإلكتروني؛ لا يُرفع إثبات يدوي.");
}
