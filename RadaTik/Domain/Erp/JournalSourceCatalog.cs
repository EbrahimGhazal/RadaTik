using RadaTik.Models.Business;

namespace RadaTik.Domain.Erp;

public enum JournalFlowSide
{
    Manual = 0,
    Inbound = 1,
    Outbound = 2,
    Settlement = 3
}

public sealed record JournalSourceDescriptor(
    JournalSourceType Type,
    string Label,
    JournalFlowSide Side,
    string? Controller,
    string? Action,
    bool PassSourceId);

public sealed record JournalSourceFlowCount(JournalSourceDescriptor Source, int Count);

/// <summary>يربط كل قيد مرحّل بمستنده الأصلي حتى تبقى المحاسبة قابلة للتتبع.</summary>
public static class JournalSourceCatalog
{
    private static readonly IReadOnlyDictionary<JournalSourceType, JournalSourceDescriptor> Map =
        new Dictionary<JournalSourceType, JournalSourceDescriptor>
        {
            [JournalSourceType.None] = new(JournalSourceType.None, "قيد يدوي", JournalFlowSide.Manual, null, null, false),
            [JournalSourceType.MaterialPurchase] = Purchase("شراء مواد مدفوع"),
            [JournalSourceType.MaterialPurchaseAccrual] = Purchase("استحقاق شراء"),
            [JournalSourceType.MaterialPurchasePayment] = new(
                JournalSourceType.MaterialPurchasePayment, "تسوية ذمم مورد", JournalFlowSide.Settlement, "MaterialPurchaseInvoices", "Details", true),
            [JournalSourceType.MaterialSales] = Sales("بيع مواد محصّل", JournalFlowSide.Outbound),
            [JournalSourceType.MaterialSalesAccrual] = Sales("استحقاق بيع", JournalFlowSide.Outbound),
            [JournalSourceType.MaterialSalesCogs] = Sales("تكلفة البضاعة", JournalFlowSide.Outbound),
            [JournalSourceType.MaterialSalesPayment] = new(
                JournalSourceType.MaterialSalesPayment, "تحصيل ذمم عميل", JournalFlowSide.Settlement, "MaterialSalesInvoices", "Details", true),
            [JournalSourceType.SubscriptionCollected] = new(
                JournalSourceType.SubscriptionCollected, "تحصيل اشتراك", JournalFlowSide.Outbound, "Receipts", "Index", false),
            [JournalSourceType.CollectionCommission] = new(
                JournalSourceType.CollectionCommission, "عمولة تحصيل", JournalFlowSide.Inbound, "CollectionPoints", "Index", false),
            [JournalSourceType.MaintenanceRevenue] = new(
                JournalSourceType.MaintenanceRevenue, "إيراد صيانة", JournalFlowSide.Outbound, "MaintenanceInvoices", "Details", true),
            [JournalSourceType.InstallationRevenue] = new(
                JournalSourceType.InstallationRevenue, "إيراد تجهيز", JournalFlowSide.Outbound, "SubscriberInstallationInvoices", "Index", false),
            [JournalSourceType.PayrollPayment] = new(
                JournalSourceType.PayrollPayment, "صرف راتب", JournalFlowSide.Inbound, "Payroll", "Index", false),
            [JournalSourceType.WarehouseAdjustment] = new(
                JournalSourceType.WarehouseAdjustment, "تسوية مخزون", JournalFlowSide.Inbound, "Warehouse", "Index", false),
            [JournalSourceType.ZakatProvision] = new(
                JournalSourceType.ZakatProvision, "مخصص زكاة", JournalFlowSide.Inbound, "CompanyAccounting", "Periods", false),
            [JournalSourceType.MoneyDiary] = new(
                JournalSourceType.MoneyDiary, "دفتر المال", JournalFlowSide.Manual, "MoneyDiary", "Index", false),
            [JournalSourceType.OpeningCapital] = new(
                JournalSourceType.OpeningCapital, "رأس المال الافتتاحي", JournalFlowSide.Manual, "LaunchWizard", "Capital", false),
        };

    public static IReadOnlyCollection<JournalSourceType> KnownTypes { get; } =
        new List<JournalSourceType>(Map.Keys);

    public static JournalSourceDescriptor Describe(JournalSourceType type) =>
        Map.TryGetValue(type, out JournalSourceDescriptor? descriptor)
            ? descriptor
            : new JournalSourceDescriptor(type, "قيد", JournalFlowSide.Manual, null, null, false);

    public static string SideLabel(JournalFlowSide side) => side switch
    {
        JournalFlowSide.Inbound => "مدخلات",
        JournalFlowSide.Outbound => "مخرجات",
        JournalFlowSide.Settlement => "تسويات",
        _ => "قيود مباشرة"
    };

    private static JournalSourceDescriptor Purchase(string label) =>
        new(label == "استحقاق شراء" ? JournalSourceType.MaterialPurchaseAccrual : JournalSourceType.MaterialPurchase,
            label,
            JournalFlowSide.Inbound,
            "MaterialPurchaseInvoices",
            "Details",
            true);

    private static JournalSourceDescriptor Sales(string label, JournalFlowSide side)
    {
        JournalSourceType type = label switch
        {
            "استحقاق بيع" => JournalSourceType.MaterialSalesAccrual,
            "تكلفة البضاعة" => JournalSourceType.MaterialSalesCogs,
            _ => JournalSourceType.MaterialSales
        };
        return new JournalSourceDescriptor(type, label, side, "MaterialSalesInvoices", "Details", true);
    }
}
