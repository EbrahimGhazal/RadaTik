using RadaTik.Models;

namespace RadaTik.Services.Payments.Settlement;

/// <summary>
/// نتيجة ما بعد إيداع المبلغ (Polymorphism): تجديد تلقائي أو محفظة فقط.
/// </summary>
public interface IPaymentSettlementOutcomeHandler
{
    bool CanHandle(ClientPaymentIntentPurpose purpose);

    Task<PaymentSettlementAllocation> AllocateAsync(
        ClientPaymentIntent intent,
        string processorUserId,
        CancellationToken ct = default);
}

public sealed class PaymentSettlementAllocation
{
    public int CyclesApplied { get; init; }
    public decimal AllocatedToSubscription { get; init; }
    public decimal AllocatedToWallet { get; init; }
    public DateTime? NewExpirationDate { get; init; }
}
