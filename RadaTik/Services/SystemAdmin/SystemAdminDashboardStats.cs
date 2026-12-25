using RadaTik.Controllers;

namespace RadaTik.Services.SystemAdmin;

/// <summary>نتيجة استعلام إحصائيات لوحة مدير النظام (بدون ViewBag).</summary>
public sealed class SystemAdminDashboardStats
{
    public int TotalCompanies { get; init; }
    public int TotalMainNetworks { get; init; }
    public int TotalSubNetworks { get; init; }
    public int TotalClients { get; init; }
    public int TotalSectors { get; init; }
    public int TotalReceivers { get; init; }
    public int TotalServers { get; init; }

    public int ActiveCompanies { get; init; }
    public int FrozenCompanies { get; init; }
    public int UnderConstructionCompanies { get; init; }

    public IReadOnlyList<StatRowItem> ClientCountByCompany { get; init; } = [];
    public IReadOnlyList<StatRowItem> ClientCountByNetwork { get; init; } = [];
    public IReadOnlyList<StatRowItem> ClientCountByServer { get; init; } = [];
    public IReadOnlyList<StatRowItem> ClientCountBySector { get; init; } = [];
    public IReadOnlyList<StatRowItem> ClientCountByReceiver { get; init; } = [];

    public IReadOnlyList<StatRowItem> SectorCountByCompany { get; init; } = [];
    public IReadOnlyList<StatRowItem> SectorCountByNetwork { get; init; } = [];
    public IReadOnlyList<StatRowItem> SectorCountByServer { get; init; } = [];

    public IReadOnlyList<StatRowItem> ReceiverCountByCompany { get; init; } = [];
    public IReadOnlyList<StatRowItem> ReceiverCountByNetwork { get; init; } = [];
    public IReadOnlyList<StatRowItem> ReceiverCountByServer { get; init; } = [];
    public IReadOnlyList<StatRowItem> ReceiverCountBySector { get; init; } = [];

    public IReadOnlyList<StatRowItem> ServerCountByCompany { get; init; } = [];
    public IReadOnlyList<CompanyDashboardRow> CompanyOverview { get; init; } = [];
}

/// <summary>صف تجميع حسب معرّف شبكة.</summary>
public sealed record NetworkIdCountRow(int NetworkId, int Count);

/// <summary>صف تجميع حسب معرّف سيرفر.</summary>
public sealed record ServerIdCountRow(int ServerId, int Count);

/// <summary>صف تجميع حسب معرّف مستقبل.</summary>
public sealed record ReceiverIdCountRow(int ReceiverId, int Count);

/// <summary>صف تجميع حسب معرّف قطاع.</summary>
public sealed record SectorIdCountRow(int SectorId, int Count);
