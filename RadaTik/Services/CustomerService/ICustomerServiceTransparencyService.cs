using RadaTik.Models;
using RadaTik.Services.Clients;

namespace RadaTik.Services.CustomerService;

public interface ICustomerServiceTransparencyService
{
    /// <summary>بطاقة شفافية للمشترك (حالة، اتصال، أسعار، طلبات مفتوحة).</summary>
    Task<CustomerServiceTransparencyBrief> BuildBriefAsync(
        int clientId,
        int networkId,
        bool runLiveDiagnosis,
        string? actorUserId,
        CancellationToken ct = default);

    Task<SubscriberFaultDiagnosisDto?> TryDiagnoseAsync(
        int clientId,
        int networkId,
        string? actorUserId,
        CancellationToken ct = default);

    string FormatDiagnosisArabic(SubscriberFaultDiagnosisDto diagnosis, decimal? estimateSyp);

    string FormatEstimatesArabic(IReadOnlyList<CustomerServicePriceQuote> quotes, string? highlightLabel);
}
