using RadaTik.Services.Clients;

namespace RadaTik.Services.Traffic;

public sealed class ClientDownloadMatchTarget
{
    public int ClientId { get; init; }
    public string UserName { get; init; } = "";
    public int? PreferredServerId { get; init; }
    public IReadOnlyCollection<int> PresenceServerIds { get; init; } = [];
}

public sealed record ClientServerDownloadSample(int ServerId, string UserName, long DownloadBytes);

/// <summary>
/// يختار عيّنة تحميل واحدة لكل مشترك عندما تظهر جلسته على أكثر من سيرفر.
/// </summary>
public static class ClientDownloadUsageSamplePicker
{
    public static IReadOnlyList<(int ClientId, long DownloadBytes)> Pick(
        IReadOnlyList<ClientDownloadMatchTarget> clients,
        IReadOnlyList<ClientServerDownloadSample> samples)
    {
        if (clients.Count == 0 || samples.Count == 0)
        {
            return [];
        }

        Dictionary<int, List<ClientServerDownloadSample>> byClient = [];
        List<ClientDownloadMatchTarget> named = clients
            .Where(c => !string.IsNullOrWhiteSpace(c.UserName))
            .ToList();

        foreach (ClientServerDownloadSample sample in samples)
        {
            string sessionName = ClientLiveConnectionMatcher.NormalizeUserName(sample.UserName);
            if (sessionName.Length == 0)
            {
                continue;
            }

            List<ClientDownloadMatchTarget> onServer = named
                .Where(c =>
                    ClientOnServer(c, sample.ServerId)
                    && NamesEqual(c.UserName, sessionName))
                .ToList();

            IEnumerable<ClientDownloadMatchTarget> hits = onServer.Count > 0
                ? onServer
                : named.Where(c => NamesEqual(c.UserName, sessionName));

            foreach (ClientDownloadMatchTarget client in hits)
            {
                if (!byClient.TryGetValue(client.ClientId, out List<ClientServerDownloadSample>? list))
                {
                    list = [];
                    byClient[client.ClientId] = list;
                }

                list.Add(sample);
            }
        }

        List<(int ClientId, long DownloadBytes)> chosen = [];
        foreach (ClientDownloadMatchTarget client in named)
        {
            if (!byClient.TryGetValue(client.ClientId, out List<ClientServerDownloadSample>? hits)
                || hits.Count == 0)
            {
                continue;
            }

            ClientServerDownloadSample pick = hits[0];
            if (client.PreferredServerId is int preferred)
            {
                ClientServerDownloadSample? preferredHit =
                    hits.FirstOrDefault(h => h.ServerId == preferred);
                if (preferredHit != null)
                {
                    pick = preferredHit;
                }
            }

            chosen.Add((client.ClientId, pick.DownloadBytes < 0 ? 0 : pick.DownloadBytes));
        }

        return chosen;
    }

    private static bool ClientOnServer(ClientDownloadMatchTarget client, int serverId) =>
        client.PreferredServerId == serverId
        || client.PresenceServerIds.Contains(serverId);

    private static bool NamesEqual(string? left, string? right) =>
        string.Equals(
            ClientLiveConnectionMatcher.NormalizeUserName(left),
            ClientLiveConnectionMatcher.NormalizeUserName(right),
            StringComparison.OrdinalIgnoreCase);
}
