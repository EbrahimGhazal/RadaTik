using RadaTik.Models;
using RadaTik.Models.Business;

namespace RadaTik.Services;

public interface ICompanyAccountingService
{
    Task<bool> HasOpeningCapitalAsync(int companyNetworkId, CancellationToken ct = default);

    Task<(bool Success, string Message)> PostOpeningCapitalAsync(
        int companyNetworkId,
        decimal amount,
        PricingCurrency currency,
        string debitAccountCode,
        string userId,
        CancellationToken ct = default);

    Task EnsureDefaultChartOfAccountsAsync(int companyNetworkId, CancellationToken ct = default);

    Task<(bool Success, string Message)> SyncPostedSourceEntryAsync(
        int companyNetworkId,
        JournalSourceType sourceType,
        int sourceId,
        DateTime entryDate,
        string description,
        string? referenceNumber,
        PricingCurrency currency,
        decimal amount,
        string debitAccountCode,
        string creditAccountCode,
        string userId,
        CancellationToken ct = default);

    Task<(bool Success, string Message)> CancelSourceEntriesAsync(
        int companyNetworkId,
        JournalSourceType sourceType,
        int sourceId,
        CancellationToken ct = default);

    Task<bool> HasPostedSourceAsync(
        int companyNetworkId,
        JournalSourceType sourceType,
        int sourceId,
        CancellationToken ct = default);

    Task<(bool Success, string Message)> SyncMoneyDiaryCashJournalAsync(
        int companyNetworkId,
        int moneyDiaryEntryId,
        DateTime entryDate,
        string description,
        PricingCurrency currency,
        decimal amount,
        bool isIncome,
        string userId,
        CancellationToken ct = default);

    Task<(bool Success, string Message)> SyncWarehouseAdjustmentAsync(
        int companyNetworkId,
        int movementOrStocktakeLineId,
        DateTime entryDate,
        string description,
        PricingCurrency currency,
        decimal amount,
        bool inventoryIncrease,
        string userId,
        CancellationToken ct = default);

    Task<(bool Success, string Message)> PostJournalEntryAsync(
        int entryId,
        int companyNetworkId,
        string postedByUserId,
        CancellationToken ct = default);
}
