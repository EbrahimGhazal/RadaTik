using RadaTik.Models;

namespace RadaTik.Controllers
{
    public class MaintenanceStatItem
    {
        public int CompanyId { get; set; }
        public string CompanyName { get; set; } = "";
        public int TotalRequests { get; set; }
        public int CompletedRequests { get; set; }
        public int SubscribersCount { get; set; }
        public double RatioPercent { get; set; }
        public double? AvgFulfillmentHours { get; set; }
        public double? SlaCompliancePercent { get; set; }
    }

    public class CollectionPointDisplayItem
    {
        public string UserId { get; set; } = "";
        public string Name { get; set; } = "";
        public string Address { get; set; } = "";
        public string Mobile { get; set; } = "";
    }

    /// <summary>عنصر إحصائية للعرض (شركة/شبكة/سيرفر... + العدد)</summary>
    public class StatRowItem
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public int Count { get; set; }
    }

    /// <summary>صف نظرة عامة لشركة في لوحة مدير النظام.</summary>
    public class CompanyDashboardRow
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public NetworkStatus Status { get; set; }
        public decimal Balance { get; set; }
        public int SubNetworks { get; set; }
        public int Clients { get; set; }
        public int Sectors { get; set; }
        public int Servers { get; set; }
        public int Receivers { get; set; }
    }
}
