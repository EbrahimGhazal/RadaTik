namespace RadaTik.Services.Clients;

public interface IClientMikroTikExpirationService
{
    Task<ClientOperationOutcome> SetAccountExpirationDateAsync(
        int clientId,
        int networkId,
        DateTime expirationDate,
        CancellationToken ct = default);

    Task<BulkExpirationUpdateResult> BulkSetAccountExpirationAsync(
        int networkId,
        IReadOnlyList<int>? clientIds,
        DateTime expirationDate,
        bool applyToAllInNetwork,
        CancellationToken ct = default);

    Task<int> HealInactiveClientsWithValidExpirationAsync(CancellationToken ct = default);
}
