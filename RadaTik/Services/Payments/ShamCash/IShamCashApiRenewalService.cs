using RadaTik.Models;
using RadaTik.Models.Business;

namespace RadaTik.Services.Payments.ShamCash;

public sealed class ShamCashApiRenewalPreview
{
    public required int ClientId { get; init; }
    public required string ClientName { get; init; }
    public required string SubscriberCode { get; init; }
    public required int NetworkId { get; init; }
    public required int CompanyNetworkId { get; init; }
    public required ShamCashInvoiceLines Invoice { get; init; }
    public string? ProfileName { get; init; }
    public OverdueRenewalPolicy OverduePolicy { get; init; }
    public int BillableMonths { get; init; }
    public IReadOnlyList<string> MonthNames { get; init; } = [];
}

public sealed class ShamCashApiRenewalStartResult
{
    public bool Success { get; init; }
    public string? ErrorMessage { get; init; }
    public int? IntentId { get; init; }
    public string? PaymentUrl { get; init; }
    public string? BillNo { get; init; }
    public ShamCashInvoiceLines? Invoice { get; init; }

    public static ShamCashApiRenewalStartResult Ok(
        int intentId,
        string paymentUrl,
        string billNo,
        ShamCashInvoiceLines invoice) =>
        new()
        {
            Success = true,
            IntentId = intentId,
            PaymentUrl = paymentUrl,
            BillNo = billNo,
            Invoice = invoice
        };

    public static ShamCashApiRenewalStartResult Fail(string message) =>
        new() { Success = false, ErrorMessage = message };
}

public interface IShamCashApiRenewalService
{
    Task<ShamCashApiRenewalPreview?> PreviewBySubscriberCodeAsync(
        string subscriberCode,
        CancellationToken ct = default);

    Task<ShamCashApiRenewalStartResult> StartRenewalPaymentAsync(
        string subscriberCode,
        string absoluteCallbackUrl,
        string absoluteRedirectUrl,
        string? actorUserId,
        CancellationToken ct = default);

    Task<ClientPaymentIntent?> GetIntentByBillNoAsync(string billNo, CancellationToken ct = default);
}
