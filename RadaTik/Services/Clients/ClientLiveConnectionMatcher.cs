using RadaTik.Services.MikroTik;

namespace RadaTik.Services.Clients;

/// <summary>
/// يطابق مشتركي قاعدة البيانات مع جلسات MikroTik <c>/ppp/active</c>.
/// </summary>
public static class ClientLiveConnectionMatcher
{
    public static string NormalizeUserName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        string name = value.Trim();
        if (name.Length >= 2 && name[0] == '"' && name[^1] == '"')
        {
            name = name[1..^1].Trim();
        }

        return name;
    }

    private static bool UserNamesEqual(string? left, string? right) =>
        MikroTikApiSupport.NamesMatch(
            NormalizeUserName(left),
            NormalizeUserName(right));

    private static bool ClientOnServer(Models.Client client, int serverId) =>
        client.MikroTikServerId == serverId
        || client.ActiveServingServerId == serverId
        || client.EffectiveServingServerId == serverId
        || (client.ServerPresences != null
            && client.ServerPresences.Any(p => p.MikroTikServerId == serverId));

    /// <summary>
    /// يُفضَّل المطابقة على نفس السيرفر (أساسي أو فعّال) + اسم المستخدم.
    /// إذا لم يوجد مشترك على ذلك السيرفر، يُطابق أي مشترك بنفس الاسم داخل الشركة
    /// (نسخ سرّ PPP بدون صف محلي على البرج الهدف).
    /// لا يشترط أن يكون الحساب نشطاً في قاعدة البيانات.
    /// </summary>
    public static HashSet<int> Match(
        IReadOnlyList<Models.Client> clients,
        IReadOnlyDictionary<int, IReadOnlyCollection<string>> activeNamesByServer)
    {
        return new HashSet<int>(MatchClientServers(clients, activeNamesByServer).Keys);
    }

    /// <summary>
    /// يُرجع لكل مشترك متصل معرّفات السيرفرات التي ظهرت جلسته النشطة عليها.
    /// </summary>
    public static Dictionary<int, HashSet<int>> MatchClientServers(
        IReadOnlyList<Models.Client> clients,
        IReadOnlyDictionary<int, IReadOnlyCollection<string>> activeNamesByServer)
    {
        Dictionary<int, HashSet<int>> connectedByClient = [];
        List<Models.Client> namedClients = clients
            .Where(c => !string.IsNullOrWhiteSpace(c.UserName))
            .ToList();

        foreach ((int serverId, IReadOnlyCollection<string> sessionNames) in activeNamesByServer)
        {
            foreach (string rawName in sessionNames)
            {
                string sessionName = NormalizeUserName(rawName);
                if (sessionName.Length == 0)
                {
                    continue;
                }

                List<Models.Client> onServer = namedClients
                    .Where(c =>
                        ClientOnServer(c, serverId)
                        && UserNamesEqual(c.UserName, sessionName))
                    .ToList();

                if (onServer.Count > 0)
                {
                    foreach (Models.Client client in onServer)
                    {
                        AddServer(connectedByClient, client.Id, serverId);
                    }

                    continue;
                }

                foreach (Models.Client client in namedClients)
                {
                    if (UserNamesEqual(client.UserName, sessionName))
                    {
                        AddServer(connectedByClient, client.Id, serverId);
                    }
                }
            }
        }

        return connectedByClient;
    }

    private static void AddServer(Dictionary<int, HashSet<int>> map, int clientId, int serverId)
    {
        if (!map.TryGetValue(clientId, out HashSet<int>? servers))
        {
            servers = [];
            map[clientId] = servers;
        }

        servers.Add(serverId);
    }
}
