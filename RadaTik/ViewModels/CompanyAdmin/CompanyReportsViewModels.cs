using RadaTik.Helpers;

namespace RadaTik.ViewModels.CompanyAdmin;

/// <summary>أنواع تقارير مدير الشركة — كل مجال تشغيلي له تقرير مستقل.</summary>
public enum CompanyReportKind
{
    // الشبكة والبنية
    Subscribers = 1,
    Sectors = 2,
    Receivers = 3,
    Servers = 4,
    Subcontractors = 5,

    // العمليات والطلبات
    MaintenanceRequests = 6,
    SpeedChangeRequests = 7,
    RenewalRequests = 8,
    InstallationInvoices = 9,
    MaintenanceInvoices = 10,

    // المالية والتحصيل
    PaymentTransactions = 11,
    MoneyDiary = 12,
    CashBoxDeposits = 13,
    CashBoxWithdrawals = 14,
    WalletTransactions = 15,
    ClientWalletTopUps = 16,

    // المستودع والمواد
    WarehouseItems = 17,
    WarehouseMovements = 18,
    MaterialPurchases = 19,
    MaterialSales = 20,

    // ERP
    ErpCustomers = 21,
    ErpSuppliers = 22,

    // الموارد البشرية
    PayrollEmployees = 23,
    PayrollPayments = 24,
    EmployeeTasks = 25,
    RewardPenalties = 26,

    // المحاسبة
    ChartOfAccounts = 27,
    JournalEntries = 28
}

public static class CompanyReportKindRules
{
    public static bool IsValid(CompanyReportKind kind) =>
        Enum.IsDefined(kind) && kind >= CompanyReportKind.Subscribers;
}

public sealed class CompanyReportsResultViewModel
{
    public required string Title { get; init; }
    public required string NetworkName { get; init; }
    public CompanyReportDateRange Range { get; init; }
    public required IReadOnlyList<string> Headers { get; init; }
    public required IReadOnlyList<IReadOnlyList<string>> Rows { get; init; }

    /// <summary>يُملأ عند إعادة إرسال النموذج لخصم الطباعة؛ يُستخدم لتلميح رسالة التأكيد.</summary>
    public CompanyReportKind Kind { get; init; }

    public CompanyReportPeriodPreset Period { get; init; }
    public DateTime? CustomFrom { get; init; }
    public DateTime? CustomTo { get; init; }

    /// <summary>سعر التصدير/الطباعة المقرب (ReportsExport) لعرضه في التأكيد؛ null إن لم يُعرّف تسعير.</summary>
    public decimal? ExportPriceHintSyp { get; init; }

    /// <summary>يُعرض فقط عندما يُنفّذ خصم مع طلب «عرض» (مثلاً إن أُضيف لاحقاً)؛ الطباعة من هذه الصفحة تُخصم عبر ChargeForPrint.</summary>
    public decimal? ChargedAmountSyp { get; init; }

    /// <summary>جدول HTML للبيانات (صفوف × أعمدة)، آمن للعرض عبر Html.Raw.</summary>
    public required string DataTableHtml { get; init; }

    /// <summary>عند وجود قالب يحتوي {{DATA_TABLE}}: HTML كامل بعد دمج الجدول داخل القالب (عرض واحد).</summary>
    public string? IntegratedBodyHtml { get; init; }

    /// <summary>عند true يُعرض المحتوى المخصص قبل/بعد الجدول بدل العنوان الافتراضي.</summary>
    public bool UseCustomTemplate { get; init; }

    public string? CustomHtmlBeforeTable { get; init; }
    public string? CustomHtmlAfterTable { get; init; }

    public IReadOnlyList<string> SelectedColumnKeys { get; init; } = [];

    public RadaTik.Services.Documents.CompanyDocumentChrome? Chrome { get; init; }
}
