using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;

namespace RadaTik.Services.Traffic;

/// <summary>
/// يجمع عيّنات التحميل لكل المشتركين المتصلين ويحدّث الاستهلاك اليومي في الخلفية.
/// </summary>
public sealed class ClientDownloadUsageSampler(
    ApplicationDbContext db,
    IClientDownloadCounterReader reader,
    ClientMonthlyDownloadService monthly,
    ILogger<ClientDownloadUsageSampler> logger)
{
    private readonly ApplicationDbContext _db = db;
    private readonly IClientDownloadCounterReader _reader = reader;
    private readonly ClientMonthlyDownloadService _monthly = monthly;
    private readonly ILogger<ClientDownloadUsageSampler> _logger = logger;

    public async Task<int> SampleAllAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<ClientServerDownloadSample> samples =
            await _reader.ReadAllActiveServersAsync(cancellationToken);
        if (samples.Count == 0)
        {
            return 0;
        }

        List<ClientDownloadMatchTarget> clients = await LoadTargetsAsync(cancellationToken);
        IReadOnlyList<(int ClientId, long DownloadBytes)> chosen =
            ClientDownloadUsageSamplePicker.Pick(clients, samples);
        if (chosen.Count == 0)
        {
            return 0;
        }

        await _monthly.ApplyRxSamplesAsync(chosen, cancellationToken);
        _logger.LogInformation(
            "تم تسجيل عيّنات التحميل لـ {Count} مشترك متصل",
            chosen.Count);
        return chosen.Count;
    }

    private async Task<List<ClientDownloadMatchTarget>> LoadTargetsAsync(
        CancellationToken cancellationToken)
    {
        var rows = await _db.Clients.AsNoTracking()
            .Where(c => c.UserName != null && c.UserName != "")
            .Select(c => new
            {
                c.Id,
                c.UserName,
                PreferredServerId = c.ActiveServingServerId ?? c.MikroTikServerId,
            })
            .ToListAsync(cancellationToken);

        var presences = await _db.ClientServerPresences.AsNoTracking()
            .Select(p => new { p.ClientId, p.MikroTikServerId })
            .ToListAsync(cancellationToken);

        Dictionary<int, List<int>> presenceByClient = [];
        foreach (var presence in presences)
        {
            if (!presenceByClient.TryGetValue(presence.ClientId, out List<int>? list))
            {
                list = [];
                presenceByClient[presence.ClientId] = list;
            }

            list.Add(presence.MikroTikServerId);
        }

        return rows.Select(row => new ClientDownloadMatchTarget
        {
            ClientId = row.Id,
            UserName = row.UserName ?? "",
            PreferredServerId = row.PreferredServerId,
            PresenceServerIds = presenceByClient.TryGetValue(row.Id, out List<int>? ids)
                ? ids
                : [],
        }).ToList();
    }
}
