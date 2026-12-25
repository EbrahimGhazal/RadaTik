using RadaTik.Models;
using RadaTik.Services.Payments.Channels;

namespace RadaTik.Services.Payments;

public interface IShamCashManualProvider
{
    ShamCashCheckoutInfo BuildCheckout(ClientPaymentIntent intent, string? qrCodePath);

    (bool Ok, string? Error) ValidateProof(string? providerTxnId);
}

/// <summary>
/// واجهة توافقية فوق <see cref="ShamCashManualPaymentChannel"/> لإبقاء الاستدعاءات القديمة.
/// </summary>
public sealed class ShamCashManualProvider(IPaymentChannelResolver channels) : IShamCashManualProvider
{
    public ShamCashCheckoutInfo BuildCheckout(ClientPaymentIntent intent, string? qrCodePath)
    {
        PaymentChannelCheckout checkout = channels.Resolve(ClientPaymentProvider.ShamCash)
            .BuildCheckout(new PaymentChannelCheckoutRequest
            {
                Intent = intent,
                QrCodePath = qrCodePath
            });

        return new ShamCashCheckoutInfo
        {
            InstructionsHtml = checkout.InstructionsHtml,
            QrCodePath = checkout.QrCodePath
        };
    }

    public (bool Ok, string? Error) ValidateProof(string? providerTxnId)
    {
        PaymentChannelProofValidation result = channels.Resolve(ClientPaymentProvider.ShamCash)
            .ValidateProof(new PaymentChannelProofRequest { ProviderTxnId = providerTxnId });
        return (result.Ok, result.Error);
    }
}
