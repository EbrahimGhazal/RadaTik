using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;

namespace RadaTik.Services.Payments.Settlement;

/// <summary>بعد الإيداع: يبقى المبلغ في المحفظة دون تجديد.</summary>
public sealed class WalletDepositSettlementHandler(ApplicationDbContext db) : IPaymentSettlementOutcomeHandler
{
    public bool CanHandle(ClientPaymentIntentPurpose purpose) =>
        purpose is ClientPaymentIntentPurpose.WalletOnly or ClientPaymentIntentPurpose.WalletTopUp;

    public async Task<PaymentSettlementAllocation> AllocateAsync(
        ClientPaymentIntent intent,
        string processorUserId,
        CancellationToken ct = default)
    {
        Client? client = await db.Clients.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == intent.ClientId, ct);
        return new PaymentSettlementAllocation
        {
            CyclesApplied = 0,
            AllocatedToSubscription = 0m,
            AllocatedToWallet = client?.Balance ?? intent.ConfirmedAmount ?? intent.ExpectedAmount,
            NewExpirationDate = client?.AccountExpirationDate
        };
    }
}
