using RadaTik.Models;

namespace RadaTik.Services.MikroTik;

public interface IMikroTikServerProvisionService
{
    Task<(FeaturePricing? Initial, FeaturePricing? Renewal)> GetServerPricingAsync(
        CancellationToken ct = default);

    Task<MikroTikServerRenewalSummary> GetRenewalSummaryAsync(
        int selectedNetworkId,
        CancellationToken ct = default);

    Task EnsureServerSubscriptionAsync(
        int companyNetworkId,
        PricingBillingPeriod renewalBillingPeriod,
        DateTime now,
        CancellationToken ct = default);

    Task<MikroTikServerCreateResult> CreateAsync(
        MikroTikServerCreateCommand command,
        CancellationToken ct = default);
}
