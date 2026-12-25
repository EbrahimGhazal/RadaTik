using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using RadaTik.Helpers;
using RadaTik.Models;

namespace RadaTik.Services.Clients;

/// <summary>حالة عرض قائمة المشتركين بعد أن يحسبها المتحكم والخدمة.</summary>
public sealed class ClientsIndexViewState
{
    public IReadOnlyList<Client> Clients { get; init; } = [];
    public string SubscriptionCutoffLabel { get; init; } = "";
    public ISet<int> ConnectedClients { get; init; } = new HashSet<int>();
    public bool ConnectionsReady { get; init; }
    public int TotalClients { get; init; }
    public int ActiveClients { get; init; }
    public int InactiveClients { get; init; }
    public int DuplicateClients { get; init; }
    public int VipClients { get; init; }
    public int NewThisMonthClients { get; init; }
    public int DisconnectedActiveClients { get; init; }
    public int ConnectedActiveClients { get; init; }
    public int OfflineOver1Clients { get; init; }
    public int OfflineOver2Clients { get; init; }
    public int OfflineOver3Clients { get; init; }
    public int OfflineUnknownClients { get; init; }
    public string InitialStatusFilter { get; init; } = "all";
    public int InitialOfflineDays { get; init; }
    public string InitialServerId { get; init; } = "";
    public string InitialReceiverId { get; init; } = "";
    public string InitialReceiverName { get; init; } = "";
    public bool CanCopyPassword { get; init; }
    public string CopyCredMode { get; init; } = "user";
    public string CopyCredTitle { get; init; } = "نسخ الحساب";
    public bool IsEmployeeAudience { get; init; }
    public bool CanCreateClients { get; init; }
    public bool CanEditClients { get; init; }
    public bool CanDeleteClients { get; init; }
    public bool CanImportFromServer { get; init; }
    public bool CanImportInfo { get; init; }
    public bool CanFreezeClients { get; init; }
    public bool CanRenewClients { get; init; }
    public bool CanCourtesyExtend { get; init; }
    public bool CanChangeSpeed { get; init; }
    public bool CanSetExpiration { get; init; }
    public bool CanCopyToTower { get; init; }
    public bool CanWalletTopUp { get; init; }
    public bool CanExportClients { get; init; }
    public bool CanViewExpiringLists { get; init; }
    public bool IsNetworkOrSystemAdmin { get; init; }
    public bool CanManageVip { get; init; }
    public bool CanRevealPasswords { get; init; }
    public bool CanSyncMikroTik { get; init; }
    public bool CanBulkSyncMikroTik { get; init; }
    public bool HasAnyServiceBulk { get; init; }
    public bool CanEditVipBenefits { get; init; }
    public decimal CompanyVipDefaultPercent { get; init; }
    public string NewSubscriberRouteName { get; init; } = "networkManager-new-subscriber-wizard";
    public decimal TotalDownloadSpeed { get; init; }
    public decimal TotalUploadSpeed { get; init; }
    public decimal ActiveSpeed { get; init; }
    public decimal InactiveSpeed { get; init; }
    public decimal ConnectedDownloadSpeed { get; init; }
    public decimal ConnectedUploadSpeed { get; init; }
    public decimal DisconnectedSpeed { get; init; }
    public double AverageDownloadSpeed { get; init; }
    public double AverageUploadSpeed { get; init; }
    public double ActivePercent { get; init; }
    public double ConnectedPercent { get; init; }
    public IDictionary<int, string> DbAccountMap { get; init; } = new Dictionary<int, string>();
    public ISet<int> PendingClientIds { get; init; } = new HashSet<int>();
    public IReadOnlyList<ClientCopyTargetServerItem> CopyTargetServers { get; init; } = [];
    public ISet<int> MultiPresenceClientIds { get; init; } = new HashSet<int>();
    public bool ClientIndexHasMore { get; init; }
    public int ClientIndexSkip { get; init; }
    public int ClientIndexTake { get; init; } = ClientIndexPageModel.DefaultWindowSize;
    public int ClientIndexLoadedCount { get; init; }
    public int ClientIndexMatchedCount { get; init; }
    public int ClientIndexPage { get; init; } = 1;
    public int ClientIndexPageSize { get; init; } = ClientIndexPageModel.DefaultWindowSize;
    public int ClientIndexPageCount { get; init; } = 1;
    public int ClientIndexRangeFrom { get; init; }
    public int ClientIndexRangeTo { get; init; }

    public static ClientsIndexViewState From(
        IEnumerable<Client>? clients,
        ViewDataDictionary viewData,
        ClaimsPrincipal user,
        HttpRequest request,
        string? areaName)
    {
        List<Client> clientList = clients?.ToList() ?? [];
        ClientIndexListStats stats = viewData["ClientIndexStats"] as ClientIndexListStats ?? new ClientIndexListStats();
        IReadOnlyDictionary<string, bool> pagePerms =
            viewData["ClientPagePermissions"] as IReadOnlyDictionary<string, bool>
            ?? new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        bool HasPagePerm(string key) => pagePerms.TryGetValue(key, out bool ok) && ok;

        string initialStatusFilter = (request.Query["status"].ToString() ?? "").Trim().ToLowerInvariant();
        HashSet<string> allowedStatusFilters = new(StringComparer.OrdinalIgnoreCase)
        {
            "all", "active", "inactive", "connected", "disconnected", "duplicate", "vip", "newthismonth",
            "offline1", "offline2", "offline3", "offlineunknown", "offlinen", "overdueinstallation"
        };
        if (!allowedStatusFilters.Contains(initialStatusFilter))
        {
            initialStatusFilter = "all";
        }

        string initialOfflineDaysRaw = (request.Query["offlineDays"].ToString() ?? "").Trim();
        int initialOfflineDays = int.TryParse(initialOfflineDaysRaw, out int parsedOfflineDays)
            && parsedOfflineDays >= 1
            && parsedOfflineDays <= 365
                ? parsedOfflineDays
                : (initialStatusFilter == "offlinen" ? 5 : 0);
        if (initialStatusFilter is "offline1" or "offline2" or "offline3")
        {
            initialOfflineDays = initialStatusFilter switch
            {
                "offline1" => 1,
                "offline2" => 2,
                _ => 3
            };
        }

        string initialServerIdRaw = (request.Query["serverId"].ToString() ?? "").Trim();
        string initialServerId = int.TryParse(initialServerIdRaw, out int parsedServerId) && parsedServerId > 0
            ? parsedServerId.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : "";
        string initialReceiverIdRaw = (request.Query["receiverId"].ToString() ?? "").Trim();
        string initialReceiverId = int.TryParse(initialReceiverIdRaw, out int parsedReceiverId) && parsedReceiverId > 0
            ? parsedReceiverId.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : "";

        bool canCopyPassword = user.IsInRole("NetworkAdministrator") || user.IsInRole("SystemAdministrator");
        bool isEmployeeAudience =
            string.Equals(viewData["ClientsAudience"] as string, "employee", StringComparison.OrdinalIgnoreCase)
            || string.Equals(areaName, "CompanyEmployee", StringComparison.OrdinalIgnoreCase)
            || user.IsInRole("CompanyEmployee")
            || user.IsInRole("EmployeeLegacy");
        bool canEditClients = HasPagePerm("Clients.Edit");
        bool isNetworkOrSystemAdmin = user.IsInRole("NetworkAdministrator") || user.IsInRole("SystemAdministrator");
        bool canFreezeClients = HasPagePerm("Clients.Freeze");
        bool canRenewClients = HasPagePerm("Clients.Renew");
        bool canCourtesyExtend = HasPagePerm("Clients.CourtesyExtend");
        bool canChangeSpeed = HasPagePerm("Clients.ChangeSpeed");
        bool canSetExpiration = HasPagePerm("Clients.SetExpiration");
        bool canManageVip = HasPagePerm("Clients.ManageVip");
        bool canSyncMikroTik = HasPagePerm("Clients.SyncMikroTik");

        int skip = viewData["ClientIndexSkip"] as int? ?? 0;
        int matched = viewData["ClientIndexMatchedCount"] as int? ?? stats.TotalClients;
        int pageSize = viewData["ClientIndexPageSize"] as int? ?? ClientIndexPageModel.DefaultWindowSize;
        int page = viewData["ClientIndexPage"] as int? ?? 1;
        int pageCount = pageSize <= 0
            ? 1
            : Math.Max(1, (int)Math.Ceiling(matched / (double)Math.Max(1, pageSize)));

        int cutoffMinutes = SubscriptionCutoff.ReadStoredMinutes(viewData["SubscriptionCutoffMinutes"]);

        return new ClientsIndexViewState
        {
            Clients = clientList,
            SubscriptionCutoffLabel = SubscriptionCutoff.Format(cutoffMinutes),
            ConnectedClients = viewData["ConnectedClientIds"] as ISet<int> ?? new HashSet<int>(),
            ConnectionsReady = viewData["ConnectionsReady"] as bool? ?? false,
            TotalClients = stats.TotalClients,
            ActiveClients = stats.ActiveClients,
            InactiveClients = stats.InactiveClients,
            DuplicateClients = stats.DuplicateClients,
            VipClients = stats.VipClients,
            NewThisMonthClients = stats.NewThisMonthClients,
            DisconnectedActiveClients = stats.DisconnectedActiveClients,
            ConnectedActiveClients = stats.ConnectedActiveClients,
            OfflineOver1Clients = stats.OfflineOver1Clients,
            OfflineOver2Clients = stats.OfflineOver2Clients,
            OfflineOver3Clients = stats.OfflineOver3Clients,
            OfflineUnknownClients = stats.OfflineUnknownClients,
            InitialStatusFilter = initialStatusFilter,
            InitialOfflineDays = initialOfflineDays,
            InitialServerId = initialServerId,
            InitialReceiverId = initialReceiverId,
            InitialReceiverName = (request.Query["receiverName"].ToString() ?? "").Trim(),
            CanCopyPassword = canCopyPassword,
            CopyCredMode = canCopyPassword ? "both" : "user",
            CopyCredTitle = canCopyPassword ? "نسخ الحساب وكلمة المرور" : "نسخ الحساب",
            IsEmployeeAudience = isEmployeeAudience,
            CanCreateClients = HasPagePerm("Clients.Create"),
            CanEditClients = canEditClients,
            CanDeleteClients = HasPagePerm("Clients.Delete"),
            CanImportFromServer = HasPagePerm("Clients.ImportFromServer"),
            CanImportInfo = HasPagePerm("Clients.ImportInfo"),
            CanFreezeClients = canFreezeClients,
            CanRenewClients = canRenewClients,
            CanCourtesyExtend = canCourtesyExtend,
            CanChangeSpeed = canChangeSpeed,
            CanSetExpiration = canSetExpiration,
            CanCopyToTower = HasPagePerm("Clients.CopyToTower"),
            CanWalletTopUp = HasPagePerm("Clients.WalletTopUp"),
            CanExportClients = HasPagePerm("Clients.Export"),
            CanViewExpiringLists = HasPagePerm("Clients.View"),
            IsNetworkOrSystemAdmin = isNetworkOrSystemAdmin,
            CanManageVip = canManageVip,
            CanRevealPasswords = HasPagePerm("Clients.RevealPasswords") || (!isEmployeeAudience && canEditClients),
            CanSyncMikroTik = canSyncMikroTik,
            CanBulkSyncMikroTik = canSyncMikroTik,
            HasAnyServiceBulk = canFreezeClients || canRenewClients || canCourtesyExtend || canChangeSpeed
                || canSetExpiration || canManageVip || canSyncMikroTik,
            CanEditVipBenefits = viewData["CanEditVipBenefits"] as bool? ?? isNetworkOrSystemAdmin,
            CompanyVipDefaultPercent = viewData["CompanyVipDefaultPercent"] as decimal? ?? 0m,
            NewSubscriberRouteName = viewData["NewSubscriberRouteName"] as string
                ?? (isEmployeeAudience ? "employee-new-subscriber-wizard" : "networkManager-new-subscriber-wizard"),
            TotalDownloadSpeed = stats.TotalDownloadSpeed,
            TotalUploadSpeed = stats.TotalUploadSpeed,
            ActiveSpeed = stats.ActiveSpeed,
            InactiveSpeed = stats.InactiveSpeed,
            ConnectedDownloadSpeed = stats.ConnectedDownloadSpeed,
            ConnectedUploadSpeed = stats.ConnectedUploadSpeed,
            DisconnectedSpeed = stats.DisconnectedSpeed,
            AverageDownloadSpeed = stats.AverageDownloadSpeed,
            AverageUploadSpeed = stats.AverageUploadSpeed,
            ActivePercent = stats.ActivePercent,
            ConnectedPercent = stats.ConnectedPercent,
            DbAccountMap = viewData["DbAccountMap"] as IDictionary<int, string> ?? new Dictionary<int, string>(),
            PendingClientIds = viewData["PendingClientIds"] as ISet<int> ?? new HashSet<int>(),
            CopyTargetServers = viewData["CopyTargetServers"] as IReadOnlyList<ClientCopyTargetServerItem>
                ?? Array.Empty<ClientCopyTargetServerItem>(),
            MultiPresenceClientIds = viewData["MultiPresenceClientIds"] as ISet<int> ?? new HashSet<int>(),
            ClientIndexHasMore = viewData["ClientIndexHasMore"] as bool? ?? false,
            ClientIndexSkip = skip,
            ClientIndexTake = viewData["ClientIndexTake"] as int? ?? ClientIndexPageModel.DefaultWindowSize,
            ClientIndexLoadedCount = clientList.Count,
            ClientIndexMatchedCount = matched,
            ClientIndexPage = page,
            ClientIndexPageSize = pageSize,
            ClientIndexPageCount = pageCount,
            ClientIndexRangeFrom = matched == 0 ? 0 : skip + 1,
            ClientIndexRangeTo = skip + clientList.Count
        };
    }
}
