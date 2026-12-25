using RadaTik.Models;

namespace RadaTik.Services;

public interface IFinancialPostingService
{
    Task<(bool Success, string Message)> PostSubscriptionCollectedAsync(
        int companyNetworkId,
        int paymentTransactionId,
        DateTime entryDate,
        PricingCurrency currency,
        decimal amount,
        string userId,
        CancellationToken ct = default);

    Task<(bool Success, string Message)> PostCollectionCommissionAsync(
        int companyNetworkId,
        int paymentTransactionId,
        DateTime entryDate,
        PricingCurrency currency,
        decimal feeAmount,
        string userId,
        CancellationToken ct = default);

    Task<(bool Success, string Message)> PostMaintenanceRevenueAsync(
        int companyNetworkId,
        int maintenanceInvoiceId,
        DateTime entryDate,
        PricingCurrency currency,
        decimal amount,
        string userId,
        CancellationToken ct = default);

    Task<(bool Success, string Message)> PostInstallationRevenueAsync(
        int companyNetworkId,
        int installationPaymentId,
        DateTime entryDate,
        PricingCurrency currency,
        decimal amount,
        bool viaWallet,
        string userId,
        CancellationToken ct = default);

    Task<(bool Success, string Message)> PostPayrollPaidAsync(
        int companyNetworkId,
        int payrollPaymentId,
        DateTime entryDate,
        PricingCurrency currency,
        decimal amount,
        string description,
        string userId,
        CancellationToken ct = default);

    Task<(bool Success, string Message)> CancelPayrollAsync(
        int companyNetworkId,
        int payrollPaymentId,
        CancellationToken ct = default);
}
