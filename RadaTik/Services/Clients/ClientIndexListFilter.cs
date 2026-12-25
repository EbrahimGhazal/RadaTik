using System.Globalization;
using RadaTik.Helpers;

namespace RadaTik.Services.Clients;

public static class ClientIndexListFilter
{
    public const int DefaultPageSize = 40;
    public const int AllPageCap = 5000;
    public static readonly int[] AllowedPageSizes = [20, 40, 100];

    public static int NormalizePageSize(int pageSize)
    {
        if (pageSize is 0 or -1)
        {
            return 0;
        }

        return AllowedPageSizes.Contains(pageSize) ? pageSize : DefaultPageSize;
    }

    public static int ResolveTake(int normalizedPageSize) =>
        normalizedPageSize <= 0 ? AllPageCap : normalizedPageSize;

    public static string NormalizeSearchText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "";
        }

        string text = value.Trim().ToLowerInvariant()
            .Replace('أ', 'ا')
            .Replace('إ', 'ا')
            .Replace('آ', 'ا')
            .Replace('ٱ', 'ا')
            .Replace('ى', 'ي')
            .Replace('ة', 'ه')
            .Replace("ـ", "", StringComparison.Ordinal);

        while (text.Contains("  ", StringComparison.Ordinal))
        {
            text = text.Replace("  ", " ", StringComparison.Ordinal);
        }

        return text;
    }

    public static bool Matches(
        ClientIndexLightRow row,
        ClientIndexListQuery query,
        HashSet<int> connectedIds,
        HashSet<int> multiPresenceIds,
        DateTime startOfMonth,
        DateTime utcNow)
    {
        if (query.ServerId is int sid)
        {
            bool home = row.MikroTikServerId == sid;
            bool serving = row.ActiveServingServerId == sid;
            if (!home && !serving)
            {
                return false;
            }
        }

        if (query.ReceiverId is int rid && row.ReceiverId != rid)
        {
            return false;
        }

        if (!MatchesStatus(row, query, connectedIds, multiPresenceIds, startOfMonth, utcNow))
        {
            return false;
        }

        string q = NormalizeSearchText(query.Search);
        if (q.Length == 0)
        {
            return true;
        }

        string hay = NormalizeSearchText(string.Join(' ',
            row.Name,
            row.PhoneNumber,
            row.UserName,
            row.DbAccount,
            row.Sid,
            row.ServerName,
            row.ReceiverName,
            row.SectorName,
            row.ProfileName));
        return hay.Contains(q, StringComparison.Ordinal);
    }

    public static List<ClientIndexLightRow> Apply(
        IEnumerable<ClientIndexLightRow> rows,
        ClientIndexListQuery query,
        HashSet<int> connectedIds,
        HashSet<int> multiPresenceIds,
        DateTime startOfMonth,
        DateTime utcNow)
    {
        List<ClientIndexLightRow> matched = rows
            .Where(r => Matches(r, query, connectedIds, multiPresenceIds, startOfMonth, utcNow))
            .ToList();
        return Sort(matched, query, connectedIds, multiPresenceIds, utcNow);
    }

    private static bool MatchesStatus(
        ClientIndexLightRow row,
        ClientIndexListQuery query,
        HashSet<int> connectedIds,
        HashSet<int> multiPresenceIds,
        DateTime startOfMonth,
        DateTime utcNow)
    {
        string status = (query.Status ?? "all").Trim();
        bool isConnected = connectedIds.Contains(row.Id);
        bool isDuplicate = row.IsCrossServerDuplicate
            || multiPresenceIds.Contains(row.Id)
            || (row.MikroTikServerId.HasValue
                && row.ActiveServingServerId.HasValue
                && row.MikroTikServerId.Value != row.ActiveServingServerId.Value);
        int? offlineDays = ClientOfflineDuration.FullOfflineDays(isConnected, row.LastSeenOnlineUtc, utcNow);
        int offlineN = query.OfflineDays > 0 ? query.OfflineDays : 5;

        return status.ToLowerInvariant() switch
        {
            "active" => row.IsActive,
            "inactive" => !row.IsActive,
            "connected" => isConnected,
            "disconnected" => row.IsActive && !isConnected,
            "offline1" => OfflineAtLeast(row, isConnected, offlineDays, 1),
            "offline2" => OfflineAtLeast(row, isConnected, offlineDays, 2),
            "offline3" => OfflineAtLeast(row, isConnected, offlineDays, 3),
            "offlinen" => OfflineAtLeast(row, isConnected, offlineDays, offlineN),
            "offlineunknown" => row.IsActive && !isConnected && !row.LastSeenOnlineUtc.HasValue,
            "duplicate" => isDuplicate,
            "vip" => row.IsVip,
            "newthismonth" => row.CreatedDate >= startOfMonth,
            "overdueinstallation" => row.IsOverdueInstallation,
            _ => true
        };
    }

    private static bool OfflineAtLeast(ClientIndexLightRow row, bool isConnected, int? offlineDays, int minDays) =>
        row.IsActive && !isConnected && offlineDays is int days && days >= minDays;

    private static List<ClientIndexLightRow> Sort(
        List<ClientIndexLightRow> rows,
        ClientIndexListQuery query,
        HashSet<int> connectedIds,
        HashSet<int> multiPresenceIds,
        DateTime utcNow)
    {
        bool asc = string.Equals(query.Dir, "asc", StringComparison.OrdinalIgnoreCase);
        string col = query.Sort ?? "createdDate";
        IOrderedEnumerable<ClientIndexLightRow> ordered = col switch
        {
            "fullName" => OrderText(rows, r => r.Name, asc),
            "phone" => OrderText(rows, r => r.PhoneNumber, asc),
            "receiver" => OrderText(rows, r => r.ReceiverName, asc),
            "sender" => OrderText(rows, r => r.SectorName, asc),
            "speed" => OrderNum(rows, r => r.DownloadMbps, asc),
            "server" => OrderText(rows, r => r.ServerName, asc),
            "serverAccount" => OrderText(rows, r => r.UserName, asc),
            "duplicate" => OrderNum(rows, r => IsDuplicate(r, multiPresenceIds) ? 1 : 0, asc),
            "dbAccount" => OrderText(rows, r => r.DbAccount, asc),
            "startDate" => OrderDate(rows, r => r.ServiceStartDate, asc),
            "endDate" or "remainingDays" => OrderDate(rows, r => r.AccountExpirationDate, asc),
            "lastRenewal" => OrderDate(rows, r => r.LastRenewalDate, asc),
            "status" => OrderNum(rows, r => r.IsActive ? 2 : 0, asc),
            "connection" => OrderNum(rows, r => ConnectionRank(r, connectedIds, utcNow), asc),
            "courtesyExtend" => OrderDate(rows, r => r.LastCourtesyExtensionAt, asc),
            "courtesyEligible" => OrderNum(rows, r => CourtesyEligible(r) ? 1 : 0, asc),
            "vip" => OrderNum(rows, r => r.IsVip ? 1 : 0, asc),
            "location" => OrderText(rows, r => r.Address, asc),
            "building" => OrderText(rows, r => r.Building, asc),
            "floor" => OrderText(rows, r => r.Floor, asc),
            "powerSource" => OrderText(rows, r => r.PowerSource, asc),
            _ => OrderDate(rows, r => r.CreatedDate, asc)
        };

        return ordered.ThenByDescending(r => r.Id).ToList();
    }

    private static bool IsDuplicate(ClientIndexLightRow row, HashSet<int> multiPresenceIds) =>
        row.IsCrossServerDuplicate
        || multiPresenceIds.Contains(row.Id)
        || (row.MikroTikServerId.HasValue
            && row.ActiveServingServerId.HasValue
            && row.MikroTikServerId.Value != row.ActiveServingServerId.Value);

    private static bool CourtesyEligible(ClientIndexLightRow row)
    {
        DateTime now = DateTime.Now;
        return !(row.LastCourtesyExtensionAt.HasValue
            && row.LastCourtesyExtensionAt.Value.Year == now.Year
            && row.LastCourtesyExtensionAt.Value.Month == now.Month);
    }

    private static decimal ConnectionRank(ClientIndexLightRow row, HashSet<int> connectedIds, DateTime utcNow)
    {
        bool connected = connectedIds.Contains(row.Id);
        int rank = connected ? 3 : (row.IsActive ? 0 : -1);
        int offline = ClientOfflineDuration.FullOfflineDays(connected, row.LastSeenOnlineUtc, utcNow) ?? 0;
        return rank * 1_000_000m + offline;
    }

    private static readonly CompareInfo ArabicCompare = CultureInfo.GetCultureInfo("ar").CompareInfo;

    private static IOrderedEnumerable<ClientIndexLightRow> OrderText(
        List<ClientIndexLightRow> rows,
        Func<ClientIndexLightRow, string?> selector,
        bool asc)
    {
        string Key(ClientIndexLightRow r) => (selector(r) ?? "").Trim();
        return asc
            ? rows.OrderBy(r => string.IsNullOrEmpty(Key(r)) ? 1 : 0)
                .ThenBy(r => Key(r), Comparer<string>.Create((a, b) => ArabicCompare.Compare(a, b, CompareOptions.IgnoreCase)))
            : rows.OrderBy(r => string.IsNullOrEmpty(Key(r)) ? 1 : 0)
                .ThenByDescending(r => Key(r), Comparer<string>.Create((a, b) => ArabicCompare.Compare(a, b, CompareOptions.IgnoreCase)));
    }

    private static IOrderedEnumerable<ClientIndexLightRow> OrderNum(
        List<ClientIndexLightRow> rows,
        Func<ClientIndexLightRow, decimal> selector,
        bool asc) =>
        asc ? rows.OrderBy(selector) : rows.OrderByDescending(selector);

    private static IOrderedEnumerable<ClientIndexLightRow> OrderDate(
        List<ClientIndexLightRow> rows,
        Func<ClientIndexLightRow, DateTime?> selector,
        bool asc)
    {
        return asc
            ? rows.OrderBy(r => selector(r).HasValue ? 0 : 1).ThenBy(r => selector(r) ?? DateTime.MaxValue)
            : rows.OrderBy(r => selector(r).HasValue ? 0 : 1).ThenByDescending(r => selector(r) ?? DateTime.MinValue);
    }

    private static IOrderedEnumerable<ClientIndexLightRow> OrderDate(
        List<ClientIndexLightRow> rows,
        Func<ClientIndexLightRow, DateTime> selector,
        bool asc) =>
        asc ? rows.OrderBy(selector) : rows.OrderByDescending(selector);
}
