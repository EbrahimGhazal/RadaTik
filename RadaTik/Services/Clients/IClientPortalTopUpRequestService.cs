using RadaTik.Models;
using RadaTik.ViewModels.ClientPortal;

namespace RadaTik.Services.Clients;

public interface IClientPortalTopUpRequestService
{
    Task<int?> ResolveNetworkIdAsync(int clientId, CancellationToken ct = default);

    Task<ClientPortalTopUpRequestViewModel> BuildFormAsync(
        Client client,
        int networkId,
        CancellationToken ct = default);

    Task<ClientPortalTopUpSubmitOutcome> SubmitAsync(
        ClientPortalTopUpSubmitCommand command,
        CancellationToken ct = default);
}
