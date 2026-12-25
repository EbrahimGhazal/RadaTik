using RadaTik.Models;

namespace RadaTik.Services.Clients;

public interface IClientMikroTikRenewalService
{
    Task<BulkRenewClientsResult> BulkRenewOneMonthAsync(
        int networkId,
        IReadOnlyList<int>? clientIds,
        CancellationToken ct = default);

    Task<ClientOperationOutcome> RenewOneMonthAsync(int clientId, int networkId, CancellationToken ct = default);

    Task<ClientOperationOutcome> RenewSubscriptionAsync(
        int clientId,
        int networkId,
        DateTime? expirationDate,
        int? renewDays,
        CancellationToken ct = default);

    Task<ClientOperationOutcome> RenewTo8thNextMonthAsync(int clientId, int networkId, CancellationToken ct = default);

    Task<ClientOperationOutcome> QuickExtendAsync(
        int clientId,
        int networkId,
        int days,
        CancellationToken ct = default);

    Task<ClientRenewSubscriptionPageModel?> BuildRenewSubscriptionPageAsync(
        int clientId,
        int networkId,
        CancellationToken ct = default);

    /// <summary>تجديد اشتراك PPPoE على كل سيرفرات حضور المشترك.</summary>
    Task RenewOnPresenceServersAsync(Client client, DateTime newExpirationDate, CancellationToken ct = default);
}
