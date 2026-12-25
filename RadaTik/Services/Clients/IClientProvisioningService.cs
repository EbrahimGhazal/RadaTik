namespace RadaTik.Services.Clients;

public interface IClientProvisioningService
{
    ClientValidationResult ValidateForCreate(Models.Client client);

    ClientValidationResult ValidateForEdit(Models.Client client, bool allowUserNameChange);

    Task<ClientCreateOutcome> CreateClientAsync(ClientCreateRequest request, CancellationToken ct = default);

    Task<bool?> TryCheckUserExistsOnMikroTikAsync(string username, int serverId);

    Task<ClientEditOutcome> UpdateClientAsync(ClientEditRequest request, CancellationToken ct = default);

    Task<ClientOperationOutcome> DeleteClientAsync(int clientId, int networkId, CancellationToken ct = default);

    /// <summary>
    /// حذف جماعي. عند تمرير perClientServerIds يُحذف الحساب من السيرفرات المختارة فقط؛
    /// إن لم يتبقَّ حضور يُحذف السجل من قاعدة البيانات، وإلا يُحدَّث الحضور فقط.
    /// </summary>
    Task<BulkDeleteClientsResult> BulkDeleteSelectedAsync(
        int networkId,
        IReadOnlyList<int>? clientIds,
        IReadOnlyDictionary<int, IReadOnlyList<int>>? perClientServerIds = null,
        CancellationToken ct = default);
}
