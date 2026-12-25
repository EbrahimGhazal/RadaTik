using RadaTik.Areas.CompanyAdmin.ViewModels;
using RadaTik.Domain.Dashboard;

namespace RadaTik.Services.Dashboard;

/// <summary>Network-scoped metrics for CompanyAdmin Dashboard Index ViewBag.</summary>
public sealed class CompanyAdminDashboardSnapshot
{
    public int TotalClients { get; init; }
    public int ActiveClients { get; init; }
    public int InactiveClients { get; init; }

    public int TotalSectors { get; init; }
    public int ActiveSectors { get; init; }

    public int TotalReceivers { get; init; }
    public int ActiveReceivers { get; init; }

    public int TotalServers { get; init; }
    public int ActiveServers { get; init; }

    public int ExpiredSubscriptions { get; init; }
    public int ExpiringInWeek { get; init; }

    public IReadOnlyList<CompanyAdminDashboardRecentClient> RecentClients { get; init; } = [];

    public PlanUsageFlow PlanUsage { get; init; } = new(0, 0m, []);

    public int NewClientsThisMonth { get; init; }
    public double ClientsChangePercent { get; init; }

    /// <summary>صيانة متأخرة على مستوى الشبكة (غير مكتملة وموعدها قبل اليوم).</summary>
    public int OverdueMaintenanceCount { get; init; }

    /// <summary>صيانة مجدولة بلا موظف مسند.</summary>
    public int UnassignedMaintenanceCount { get; init; }

    /// <summary>تركيبات متأخرة (فاتورة تجهيز مفتوحة وموعدها قبل اليوم).</summary>
    public int OverdueInstallationCount { get; init; }
}

/// <summary>Network-scoped counts for CompanyAdmin Operations hub.</summary>
public sealed class CompanyAdminOperationsSnapshot
{
    public int ExpiredSubscriptions { get; init; }
    public int ExpiringInWeek { get; init; }
    public int PendingRequests { get; init; }
    public int PendingEmployeeApprovals { get; init; }
    public int PendingRenewalRequests { get; init; }
    public int PendingClientTopUps { get; init; }
}
