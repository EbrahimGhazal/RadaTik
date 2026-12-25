using RadaTik.Models;

namespace RadaTik.Services.Clients;

public enum ClientListAccessOutcome
{
    Ok,
    RequiresLogin,
    Forbidden,
    RequiresNetworkSelection,
    NotFound
}

public sealed class ClientIndexListStats
{
    public int TotalClients { get; init; }
    public int ActiveClients { get; init; }
    public int InactiveClients { get; init; }
    public int DuplicateClients { get; init; }
    public int VipClients { get; init; }
    public int NewThisMonthClients { get; init; }
    public int ConnectedActiveClients { get; init; }
    public int DisconnectedActiveClients { get; init; }
    public int OfflineUnknownClients { get; init; }
    public int OfflineOver1Clients { get; init; }
    public int OfflineOver2Clients { get; init; }
    public int OfflineOver3Clients { get; init; }
    public decimal TotalDownloadSpeed { get; init; }
    public decimal TotalUploadSpeed { get; init; }
    public decimal ActiveSpeed { get; init; }
    public decimal InactiveSpeed { get; init; }
    public decimal ConnectedDownloadSpeed { get; init; }
    public decimal ConnectedUploadSpeed { get; init; }
    public decimal DisconnectedSpeed { get; init; }

    public double AverageDownloadSpeed =>
        TotalClients > 0 ? Math.Round((double)TotalDownloadSpeed / TotalClients, 1) : 0;

    public double AverageUploadSpeed =>
        TotalClients > 0 ? Math.Round((double)TotalUploadSpeed / TotalClients, 1) : 0;

    public double ActivePercent =>
        TotalClients > 0 ? Math.Round((double)ActiveClients / TotalClients * 100, 0) : 0;

    public double ConnectedPercent =>
        TotalClients > 0 ? Math.Round((double)ConnectedActiveClients / TotalClients * 100, 0) : 0;
}

public sealed class ClientIndexPageModel
{
    /// <summary>حجم صفحة العرض الافتراضي. البحث والفلترة يتمّان على كامل سجلات الشركة.</summary>
    public const int DefaultWindowSize = ClientIndexListFilter.DefaultPageSize;

    public ClientListAccessOutcome Access { get; init; }
    public List<Client> Clients { get; init; } = [];
    public Dictionary<int, string> DbAccountMap { get; init; } = new();
    public HashSet<int> PendingClientIds { get; init; } = [];
    public HashSet<int> ConnectedClientIds { get; init; } = [];
    /// <summary>true إذا كانت حالة الاتصال جاهزة من التخزين المؤقت (بدون انتظار MikroTik).</summary>
    public bool ConnectionsReady { get; init; }
    public List<Network> AvailableNetworks { get; init; } = [];
    public int? CurrentNetworkId { get; init; }
    public IReadOnlyList<ClientCopyTargetServerItem> CopyTargetServers { get; init; } = [];

    /// <summary>معرّفات المشتركين الذين لديهم حضور على أكثر من سيرفر (بدون تحميل ServerPresences).</summary>
    public HashSet<int> MultiPresenceClientIds { get; init; } = [];

    /// <summary>مشتركون بفاتورة تجهيز أولي مفتوحة وموعد تركيب قبل اليوم.</summary>
    public HashSet<int> OverdueInstallationClientIds { get; init; } = [];

    /// <summary>إجمالي مشتركي الشركة (بدون فلتر البحث/الحالة).</summary>
    public int TotalCount { get; init; }
    /// <summary>عدد السجلات المطابقة للبحث والفلتر الحالي.</summary>
    public int MatchedCount { get; init; }
    public int Skip { get; init; }
    public int Take { get; init; } = DefaultWindowSize;
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = DefaultWindowSize;
    public bool HasMore => Skip + Clients.Count < MatchedCount;
    public ClientIndexListStats Stats { get; init; } = new();
    public IReadOnlyList<ClientIndexMatchItem> MatchItems { get; init; } = [];
    public IReadOnlyDictionary<string, bool> PagePermissions { get; init; }
        = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
}

public sealed class ClientPresenceServerItem
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
}

public sealed class ClientDetailsPageModel
{
    public ClientListAccessOutcome Access { get; init; }
    public Client? Client { get; init; }
    public bool IsPendingClientApproval { get; init; }
    public string? RenewalBlockedMessage { get; init; }
    public Client? MikroTikInfo { get; init; }
    public string? MikroTikError { get; init; }
    public bool IsClientView { get; init; }
    public bool IsClientOnly { get; init; }
    public bool CanEditClient { get; init; }
    public List<ClientTopUpTransaction> RecentTopUps { get; init; } = [];
}
