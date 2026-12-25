namespace RadaTik.Services.Clients;

public interface IClientSelectedExportService
{
    Task<(string? Error, SelectedClientsExportViewModel? Model)> BuildSelectedExportAsync(
        int networkId,
        IReadOnlyList<int> clientIds,
        CancellationToken ct = default);
}
