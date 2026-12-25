using RadaTik.Models;

namespace RadaTik.Services;

public interface IClientOperationsHubService
{
    Task<ClientOperationsHubViewModel?> LoadAsync(
        Client client,
        IReadOnlyCollection<int> companyScopeNetworkIds,
        CancellationToken cancellationToken = default);
}
