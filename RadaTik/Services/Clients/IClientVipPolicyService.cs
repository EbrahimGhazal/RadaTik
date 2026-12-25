using RadaTik.Models;

namespace RadaTik.Services.Clients;

/// <summary>الباقة التي يُحتسب منها سعر التجديد، بمعزل عن سرعة مؤقتة مطبّقة على الراوتر.</summary>
public readonly record struct BillableInternetPackage(
    int ProfileId,
    string? Name,
    decimal Price,
    decimal VatPercentage,
    bool PricedFromBaseProfile);

public interface IClientVipPolicyService
{
    Task<CompanyVipPolicy> GetCompanyPolicyAsync(int? networkId, CancellationToken ct = default);

    Task<decimal> ApplyPackageDiscountAsync(decimal basePrice, Client client, CancellationToken ct = default);

    /// <summary>
    /// باقة الفوترة: السرعة الأساسية عند وجود جدولة مؤقتة أو دورية مطبّقة، وإلا البروفايل الحالي.
    /// </summary>
    Task<BillableInternetPackage> ResolveBillablePackageAsync(Client client, CancellationToken ct = default);

    Task<(decimal BasePrice, decimal VatAmount, decimal Total)> ApplyMonthlyPriceAsync(
        Client client,
        CancellationToken ct = default);

    Task<bool> IsProtectedFromAutoDisableAsync(Client client, DateTime now, CancellationToken ct = default);

    Task<bool> IsProtectedFromAutoDisableAsync(Client client, DateTime now, DateTime effectiveExpiration, CancellationToken ct = default);
}
