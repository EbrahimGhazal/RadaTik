namespace RadaTik.Services;

public interface IFinancialReconciliationService
{
    Task<FinancialReconciliationSnapshot> GetSnapshotAsync(
        int companyNetworkId,
        CancellationToken ct = default);
}
