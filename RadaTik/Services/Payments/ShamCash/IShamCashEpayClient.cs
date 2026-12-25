namespace RadaTik.Services.Payments.ShamCash;

public interface IShamCashEpayClient
{
    bool IsReady { get; }

    Task<ShamCashBill> CreateBillAsync(ShamCashCreateBillRequest request, CancellationToken ct = default);

    Task<ShamCashBill> GetBillAsync(string billNo, CancellationToken ct = default);

    ShamCashWebhookEvent ParseWebhook(string rawBody);
}
