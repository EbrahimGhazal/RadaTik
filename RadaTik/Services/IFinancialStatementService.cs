using RadaTik.Models;

namespace RadaTik.Services;

public interface IFinancialStatementService
{
    Task<ProfitAndLossStatement> BuildProfitAndLossAsync(
        int companyNetworkId,
        DateTime fromDate,
        DateTime toDate,
        PricingCurrency currency,
        CancellationToken ct = default);

    Task<BalanceSheetStatement> BuildBalanceSheetAsync(
        int companyNetworkId,
        DateTime asOfDate,
        PricingCurrency currency,
        CancellationToken ct = default);
}
