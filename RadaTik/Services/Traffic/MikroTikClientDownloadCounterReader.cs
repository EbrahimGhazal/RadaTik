using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;

namespace RadaTik.Services.Traffic;

public sealed class MikroTikClientDownloadCounterReader(
    ApplicationDbContext db,
    ClientPppSessionReadinessService readiness,
    ILogger<MikroTikClientDownloadCounterReader> logger) : IClientDownloadCounterReader
{
    private readonly ApplicationDbContext _db = db;
    private readonly ClientPppSessionReadinessService _readiness = readiness;
    private readonly ILogger<MikroTikClientDownloadCounterReader> _logger = logger;

    public async Task<IReadOnlyList<ClientServerDownloadSample>> ReadAllActiveServersAsync(
        CancellationToken cancellationToken = default)
    {
        List<MikroTikServer> servers = await _db.MikroTikServers
            .AsNoTracking()
            .Where(s => s.IsActive)
            .ToListAsync(cancellationToken);

        if (servers.Count == 0)
        {
            return [];
        }

        List<ClientServerDownloadSample> samples = [];
        using SemaphoreSlim gate = new(2);
        await Task.WhenAll(servers.Select(async server =>
        {
            await gate.WaitAsync(cancellationToken);
            try
            {
                IReadOnlyList<ClientOnlineDownloadCounter> counters =
                    await ReadServerAsync(server, cancellationToken);
                lock (samples)
                {
                    foreach (ClientOnlineDownloadCounter counter in counters)
                    {
                        samples.Add(new ClientServerDownloadSample(
                            server.Id,
                            counter.UserName,
                            counter.DownloadBytes));
                    }
                }
            }
            finally
            {
                gate.Release();
            }
        }));

        return samples;
    }

    private async Task<IReadOnlyList<ClientOnlineDownloadCounter>> ReadServerAsync(
        MikroTikServer server,
        CancellationToken cancellationToken)
    {
        try
        {
            Task<IReadOnlyList<ClientOnlineDownloadCounter>> read = Task.Run(
                () => _readiness.ReadOnlineDownloadCounters(server),
                cancellationToken);
            return await read.WaitAsync(TimeSpan.FromSeconds(45), cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "تعذر قراءة عدّادات التحميل من السيرفر {ServerId} ({Host})",
                server.Id,
                server.Host);
            return [];
        }
    }
}
