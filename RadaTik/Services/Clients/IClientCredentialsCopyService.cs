namespace RadaTik.Services.Clients;

public interface IClientCredentialsCopyService
{
    Task<ClientCopyCredentialsResult> GetCredentialsAsync(
        int networkId,
        int clientId,
        CancellationToken ct = default);
}
