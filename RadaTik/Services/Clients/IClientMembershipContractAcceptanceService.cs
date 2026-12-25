using RadaTik.Models;

namespace RadaTik.Services.Clients;

public interface IClientMembershipContractAcceptanceService
{
    Task<bool> HasAcceptedAsync(int clientId, CancellationToken ct = default);

    Task<ClientMembershipContractAcceptance?> GetAcceptanceAsync(int clientId, CancellationToken ct = default);

    Task<(bool Ok, string? Error, ClientMembershipContractAcceptance? Acceptance)> AcceptAsync(
        Client client,
        ApplicationUser user,
        string signerFullName,
        string signatureDataUrl,
        string? ipAddress,
        string? userAgent,
        CancellationToken ct = default);

    Task<ClientContractPrintViewData?> BuildUnsignedPreviewAsync(Client client, CancellationToken ct = default);
}
