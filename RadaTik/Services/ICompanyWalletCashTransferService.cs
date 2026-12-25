namespace RadaTik.Services;

public interface ICompanyWalletCashTransferService
{
    Task<CompanyWalletCashTransferResult> WithdrawCompanyCashBoxForTopUpApprovalAsync(
        int companyNetworkId,
        int topUpRequestId,
        decimal amountSyp,
        string userId,
        CancellationToken ct = default);
}
