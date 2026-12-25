using RadaTik.Models;

namespace RadaTik.Services.Payments.Channels;

/// <summary>قناة شام كاش اليدوية (تعليمات + تحقق شكلي لرقم العملية).</summary>
public sealed class ShamCashManualPaymentChannel : IPaymentChannel
{
    public const string ChannelKey = "ShamCash";

    public string Key => ChannelKey;

    public ClientPaymentProvider Provider => ClientPaymentProvider.ShamCash;

    public bool Supports(PaymentIntentKind kind) =>
        kind is PaymentIntentKind.SubscriptionRenewal
            or PaymentIntentKind.SubscriberWalletTopUp
            or PaymentIntentKind.ActorWalletFunding;

    public PaymentChannelCheckout BuildCheckout(PaymentChannelCheckoutRequest request)
    {
        ClientPaymentIntent intent = request.Intent;
        string html =
            $"""
             <ol class="mb-0">
               <li>حوّل عبر شام كاش المبلغ بالضبط: <strong>{intent.ExpectedAmount:N0}</strong> ل.س.</li>
               <li>ضع في ملاحظة التحويل كودك الثابت (أرقام فقط): <strong class="font-monospace">{intent.PublicCode}</strong></li>
               <li>يمكن التحويل من أي حساب شام كاش.</li>
               <li>بعد التحويل أدخل رقم العملية وارفع صورة الإيصال.</li>
             </ol>
             """;

        return new PaymentChannelCheckout
        {
            InstructionsHtml = html,
            QrCodePath = request.QrCodePath
        };
    }

    public PaymentChannelProofValidation ValidateProof(PaymentChannelProofRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.ProviderTxnId))
        {
            return PaymentChannelProofValidation.Fail("يرجى إدخال رقم عملية شام كاش.");
        }

        string trimmed = request.ProviderTxnId.Trim();
        if (trimmed.Length < 4 || trimmed.Length > 120)
        {
            return PaymentChannelProofValidation.Fail("رقم العملية غير صالح.");
        }

        return PaymentChannelProofValidation.Success();
    }
}
