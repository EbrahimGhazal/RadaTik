using RadaTik.Models;

namespace RadaTik.Services.Payments;

public interface IClientPaymentIntentService
{
    Task<bool> IsEnabledForClientNetworkAsync(int networkId, CancellationToken ct = default);

    Task<SmartPayCheckoutViewModel> BuildCheckoutFormAsync(
        Client client,
        int networkId,
        CancellationToken ct = default);

    Task<SmartPayServiceResult> CreateIntentAsync(
        CreateSmartPayIntentCommand command,
        CancellationToken ct = default);

    Task<SmartPayIntentDetailsViewModel?> GetDetailsForClientAsync(
        int intentId,
        int clientId,
        CancellationToken ct = default);

    Task<SmartPayServiceResult> SubmitProofAsync(
        SubmitSmartPayProofCommand command,
        CancellationToken ct = default);

    Task ExpireOverdueAsync(CancellationToken ct = default);
}
