namespace RadaTik.Services.Clients;

public interface IClientSelfRenewalService
{
    Task<ClientOperationOutcome> RenewFromWalletAsync(
        int clientId,
        string? actorUserId = null,
        CancellationToken ct = default);
}
