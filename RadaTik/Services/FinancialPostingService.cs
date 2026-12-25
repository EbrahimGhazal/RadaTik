using RadaTik.Models;
using RadaTik.Models.Business;

namespace RadaTik.Services;

/// <summary>
/// واجهة ترحيل موحّدة لأحداث التشغيل إلى دفتر الأستاذ.
/// كل حدث يمر عبر SourceType/SourceId لضمان إعادة المزامنة دون تكرار.
/// </summary>
public sealed class FinancialPostingService(ICompanyAccountingService ledger) : IFinancialPostingService
{
    private readonly ICompanyAccountingService _ledger = ledger;

    public Task<(bool Success, string Message)> PostSubscriptionCollectedAsync(
        int companyNetworkId,
        int paymentTransactionId,
        DateTime entryDate,
        PricingCurrency currency,
        decimal amount,
        string userId,
        CancellationToken ct = default) =>
        _ledger.SyncPostedSourceEntryAsync(
            companyNetworkId,
            JournalSourceType.SubscriptionCollected,
            paymentTransactionId,
            entryDate,
            $"إيراد تحصيل اشتراك — عملية دفع #{paymentTransactionId}",
            $"SUB-{paymentTransactionId}",
            currency,
            amount,
            CompanyAccountingService.WalletAccountCode,
            CompanyAccountingService.ServiceRevenueAccountCode,
            userId,
            ct);

    public Task<(bool Success, string Message)> PostCollectionCommissionAsync(
        int companyNetworkId,
        int paymentTransactionId,
        DateTime entryDate,
        PricingCurrency currency,
        decimal feeAmount,
        string userId,
        CancellationToken ct = default) =>
        _ledger.SyncPostedSourceEntryAsync(
            companyNetworkId,
            JournalSourceType.CollectionCommission,
            paymentTransactionId,
            entryDate,
            $"عمولة تحصيل — عملية دفع #{paymentTransactionId}",
            $"COM-{paymentTransactionId}",
            currency,
            feeAmount,
            CompanyAccountingService.CommissionExpenseAccountCode,
            CompanyAccountingService.WalletAccountCode,
            userId,
            ct);

    public Task<(bool Success, string Message)> PostMaintenanceRevenueAsync(
        int companyNetworkId,
        int maintenanceInvoiceId,
        DateTime entryDate,
        PricingCurrency currency,
        decimal amount,
        string userId,
        CancellationToken ct = default) =>
        _ledger.SyncPostedSourceEntryAsync(
            companyNetworkId,
            JournalSourceType.MaintenanceRevenue,
            maintenanceInvoiceId,
            entryDate,
            $"إيراد صيانة — فاتورة #{maintenanceInvoiceId}",
            $"MNT-{maintenanceInvoiceId}",
            currency,
            amount,
            CompanyAccountingService.WalletAccountCode,
            CompanyAccountingService.ServiceRevenueAccountCode,
            userId,
            ct);

    public Task<(bool Success, string Message)> PostInstallationRevenueAsync(
        int companyNetworkId,
        int installationPaymentId,
        DateTime entryDate,
        PricingCurrency currency,
        decimal amount,
        bool viaWallet,
        string userId,
        CancellationToken ct = default) =>
        _ledger.SyncPostedSourceEntryAsync(
            companyNetworkId,
            JournalSourceType.InstallationRevenue,
            installationPaymentId,
            entryDate,
            $"إيراد تجهيز مشترك — دفعة #{installationPaymentId}",
            $"INS-{installationPaymentId}",
            currency,
            amount,
            viaWallet
                ? CompanyAccountingService.WalletAccountCode
                : CompanyAccountingService.CashAccountCode,
            CompanyAccountingService.ServiceRevenueAccountCode,
            userId,
            ct);

    public Task<(bool Success, string Message)> PostPayrollPaidAsync(
        int companyNetworkId,
        int payrollPaymentId,
        DateTime entryDate,
        PricingCurrency currency,
        decimal amount,
        string description,
        string userId,
        CancellationToken ct = default) =>
        _ledger.SyncPostedSourceEntryAsync(
            companyNetworkId,
            JournalSourceType.PayrollPayment,
            payrollPaymentId,
            entryDate,
            description,
            $"PAY-{payrollPaymentId}",
            currency,
            amount,
            CompanyAccountingService.SalaryExpenseAccountCode,
            CompanyAccountingService.CashAccountCode,
            userId,
            ct);

    public Task<(bool Success, string Message)> CancelPayrollAsync(
        int companyNetworkId,
        int payrollPaymentId,
        CancellationToken ct = default) =>
        _ledger.CancelSourceEntriesAsync(
            companyNetworkId,
            JournalSourceType.PayrollPayment,
            payrollPaymentId,
            ct);
}
