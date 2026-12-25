namespace RadaTik.Services.Clients;

public interface IClientRowSnapshotService
{
    Task<IReadOnlyList<ClientRowSnapshotItem>> GetRowsAsync(
        int networkId,
        IReadOnlyList<int> clientIds,
        CancellationToken ct = default);
}
