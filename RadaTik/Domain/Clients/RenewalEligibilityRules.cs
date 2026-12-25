using RadaTik.Domain.Common;
using RadaTik.Domain.Funding;

namespace RadaTik.Domain.Clients;

/// <summary>قواعد أهلية تجديد الاشتراك من المحفظة (فواتير صيانة + رصيد).</summary>
public static class RenewalEligibilityRules
{
    public static bool CanRenewFromWallet(
        bool invoicesAllowRenewal,
        decimal walletBalance,
        decimal amountDue) =>
        amountDue > 0m
        && invoicesAllowRenewal
        && WalletAffordability.CanAfford(walletBalance, amountDue);

    public static ServiceResult EnsureNoBlockingInvoices(
        bool canRenew,
        int pendingInvoicesCount,
        decimal totalOutstanding)
    {
        if (canRenew)
        {
            return ServiceResult.Ok();
        }

        return ServiceResult.Fail(
            $"لا يمكن تنفيذ التجديد حالياً قبل تسديد جميع فواتير الصيانة المستحقة (عدد الفواتير: {pendingInvoicesCount}، إجمالي المستحقات: {totalOutstanding:N0} ل.س).");
    }
}
