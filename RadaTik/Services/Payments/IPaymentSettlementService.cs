using RadaTik.Models;

namespace RadaTik.Services.Payments;

public interface IPaymentSettlementService
{
    Task<SmartPaySettlementResult> ApproveAsync(
        int intentId,
        string processorUserId,
        ClientWalletTopUpRecipientTarget expectedTarget,
        int? collectionPointAccountIdForCpTarget,
        decimal? confirmedAmount = null,
        string? adminNotes = null,
        CancellationToken ct = default);

    Task<SmartPaySettlementResult> RejectAsync(
        int intentId,
        string processorUserId,
        ClientWalletTopUpRecipientTarget expectedTarget,
        int? collectionPointAccountIdForCpTarget,
        string? adminNotes = null,
        CancellationToken ct = default);
}
