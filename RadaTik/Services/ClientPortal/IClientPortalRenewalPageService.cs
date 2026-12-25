using RadaTik.Models;
using RadaTik.ViewModels.ClientPortal;

namespace RadaTik.Services.ClientPortal;

public interface IClientPortalRenewalPageService
{
    Task<RenewSubscriptionViewModel> BuildPageAsync(Client client, CancellationToken ct = default);
}
