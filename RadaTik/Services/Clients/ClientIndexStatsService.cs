namespace RadaTik.Services.Clients;

public interface IClientIndexStatsService
{
    ClientIndexListStats Build(
        IReadOnlyList<ClientIndexLightRow> rows,
        IReadOnlySet<int> multiPresenceIds,
        IReadOnlySet<int> connectedIds,
        bool connectionsReady,
        DateTime offlineUtcNow,
        DateTime startOfMonth);
}

/// <summary>يحسب مؤشرات قائمة المشتركين من صفوف خفيفة، بلا قراءة من العرض.</summary>
public sealed class ClientIndexStatsService : IClientIndexStatsService
{
    public ClientIndexListStats Build(
        IReadOnlyList<ClientIndexLightRow> rows,
        IReadOnlySet<int> multiPresenceIds,
        IReadOnlySet<int> connectedIds,
        bool connectionsReady,
        DateTime offlineUtcNow,
        DateTime startOfMonth)
    {
        int totalClients = 0;
        int activeClients = 0;
        int inactiveClients = 0;
        int duplicateClients = 0;
        int vipClients = 0;
        int newThisMonthClients = 0;
        int connectedActiveClients = 0;
        int disconnectedActiveClients = 0;
        int offlineUnknownClients = 0;
        int offlineOver1Clients = 0;
        int offlineOver2Clients = 0;
        int offlineOver3Clients = 0;
        decimal totalDownloadSpeed = 0m;
        decimal totalUploadSpeed = 0m;
        decimal activeSpeed = 0m;
        decimal inactiveSpeed = 0m;
        decimal connectedDownloadSpeed = 0m;
        decimal connectedUploadSpeed = 0m;
        decimal disconnectedSpeed = 0m;

        foreach (ClientIndexLightRow item in rows)
        {
            totalClients++;
            if (item.IsActive)
            {
                activeClients++;
            }
            else
            {
                inactiveClients++;
            }

            if (multiPresenceIds.Contains(item.Id) || item.IsCrossServerDuplicate)
            {
                duplicateClients++;
            }

            if (item.IsVip)
            {
                vipClients++;
            }

            if (item.CreatedDate >= startOfMonth)
            {
                newThisMonthClients++;
            }

            bool isConnected = connectedIds.Contains(item.Id);
            if (item.IsActive && isConnected)
            {
                connectedActiveClients++;
            }

            if (item.IsActive && !isConnected)
            {
                disconnectedActiveClients++;
            }

            if (connectionsReady && item.IsActive && !isConnected && item.LastSeenOnlineUtc == null)
            {
                offlineUnknownClients++;
            }

            if (connectionsReady && Helpers.ClientOfflineDuration.IsOfflineAtLeast(item.IsActive, isConnected, item.LastSeenOnlineUtc, 1, offlineUtcNow))
            {
                offlineOver1Clients++;
            }

            if (connectionsReady && Helpers.ClientOfflineDuration.IsOfflineAtLeast(item.IsActive, isConnected, item.LastSeenOnlineUtc, 2, offlineUtcNow))
            {
                offlineOver2Clients++;
            }

            if (connectionsReady && Helpers.ClientOfflineDuration.IsOfflineAtLeast(item.IsActive, isConnected, item.LastSeenOnlineUtc, 3, offlineUtcNow))
            {
                offlineOver3Clients++;
            }

            decimal downloadSpeed = item.DownloadMbps;
            decimal uploadSpeed = item.UploadMbps;
            if (downloadSpeed <= 0 && uploadSpeed <= 0 && !string.IsNullOrEmpty(item.ProfileName))
            {
                System.Text.RegularExpressions.Match numbers =
                    System.Text.RegularExpressions.Regex.Match(item.ProfileName, @"\d+");
                if (numbers.Success && int.TryParse(numbers.Value, out int parsedSpeed))
                {
                    downloadSpeed = parsedSpeed;
                    uploadSpeed = parsedSpeed;
                }
            }

            if (downloadSpeed > 0 || uploadSpeed > 0)
            {
                totalDownloadSpeed += downloadSpeed;
                totalUploadSpeed += uploadSpeed;
                if (item.IsActive)
                {
                    activeSpeed += downloadSpeed;
                    if (isConnected)
                    {
                        connectedDownloadSpeed += downloadSpeed;
                        connectedUploadSpeed += uploadSpeed;
                    }
                    else
                    {
                        disconnectedSpeed += downloadSpeed;
                    }
                }
                else
                {
                    inactiveSpeed += downloadSpeed;
                    if (isConnected)
                    {
                        connectedDownloadSpeed += downloadSpeed;
                        connectedUploadSpeed += uploadSpeed;
                    }
                }
            }
        }

        return new ClientIndexListStats
        {
            TotalClients = totalClients,
            ActiveClients = activeClients,
            InactiveClients = inactiveClients,
            DuplicateClients = duplicateClients,
            VipClients = vipClients,
            NewThisMonthClients = newThisMonthClients,
            ConnectedActiveClients = connectedActiveClients,
            DisconnectedActiveClients = disconnectedActiveClients,
            OfflineUnknownClients = offlineUnknownClients,
            OfflineOver1Clients = offlineOver1Clients,
            OfflineOver2Clients = offlineOver2Clients,
            OfflineOver3Clients = offlineOver3Clients,
            TotalDownloadSpeed = totalDownloadSpeed,
            TotalUploadSpeed = totalUploadSpeed,
            ActiveSpeed = activeSpeed,
            InactiveSpeed = inactiveSpeed,
            ConnectedDownloadSpeed = connectedDownloadSpeed,
            ConnectedUploadSpeed = connectedUploadSpeed,
            DisconnectedSpeed = disconnectedSpeed
        };
    }
}
