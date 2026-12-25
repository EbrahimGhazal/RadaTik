namespace RadaTik.Services.Traffic;

public interface IClientDownloadCounterReader
{
    Task<IReadOnlyList<ClientServerDownloadSample>> ReadAllActiveServersAsync(
        CancellationToken cancellationToken = default);
}
