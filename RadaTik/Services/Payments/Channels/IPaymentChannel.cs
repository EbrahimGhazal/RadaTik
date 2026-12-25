using RadaTik.Models;

namespace RadaTik.Services.Payments.Channels;

/// <summary>نوع عملية الدفع التي تدعمها القناة.</summary>
public enum PaymentIntentKind
{
    SubscriptionRenewal = 1,
    SubscriberWalletTopUp = 2,
    ActorWalletFunding = 3
}

/// <summary>
/// قناة دفع قابلة للاستبدال (Polymorphism).
/// إضافة مزوّد جديد = class جديد + تسجيل DI دون لمس منطق التسوية/التجديد.
/// </summary>
public interface IPaymentChannel
{
    string Key { get; }

    ClientPaymentProvider Provider { get; }

    bool Supports(PaymentIntentKind kind);

    PaymentChannelCheckout BuildCheckout(PaymentChannelCheckoutRequest request);

    PaymentChannelProofValidation ValidateProof(PaymentChannelProofRequest request);
}

public sealed class PaymentChannelCheckoutRequest
{
    public required ClientPaymentIntent Intent { get; init; }
    public string? QrCodePath { get; init; }
}

public sealed class PaymentChannelCheckout
{
    public string InstructionsHtml { get; init; } = string.Empty;
    public string? QrCodePath { get; init; }
}

public sealed class PaymentChannelProofRequest
{
    public string? ProviderTxnId { get; init; }
}

public sealed class PaymentChannelProofValidation
{
    public bool Ok { get; init; }
    public string? Error { get; init; }

    public static PaymentChannelProofValidation Success() => new() { Ok = true };

    public static PaymentChannelProofValidation Fail(string error) =>
        new() { Ok = false, Error = error };
}

public interface IPaymentChannelResolver
{
    IPaymentChannel Resolve(ClientPaymentProvider provider);

    IPaymentChannel Resolve(string key);

    IReadOnlyList<IPaymentChannel> All { get; }
}
