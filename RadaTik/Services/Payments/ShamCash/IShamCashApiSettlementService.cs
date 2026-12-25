namespace RadaTik.Services.Payments.ShamCash;

public interface IShamCashApiSettlementService
{
    Task<SmartPaySettlementResult> SettlePaidAsync(
        string billNo,
        long? tranId,
        string? rawEventJson,
        CancellationToken ct = default);

    Task<SmartPaySettlementResult> MarkExpiredAsync(
        string billNo,
        string? rawEventJson,
        CancellationToken ct = default);
}
