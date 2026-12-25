using System.Globalization;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Models.Business;
using RadaTik.ViewModels.CompanyAdmin;

namespace RadaTik.Services.Reports;

public static partial class ReportPrintColumns
{
    private static IReadOnlyList<ReportColumnOption> SelectableExtended(CompanyReportKind kind) => kind switch
    {
        CompanyReportKind.MaintenanceRequests => MaintenanceRequestCols,
        CompanyReportKind.SpeedChangeRequests => SpeedChangeCols,
        CompanyReportKind.RenewalRequests => RenewalCols,
        CompanyReportKind.InstallationInvoices => InstallationInvoiceCols,
        CompanyReportKind.MaintenanceInvoices => MaintenanceInvoiceCols,
        CompanyReportKind.PaymentTransactions => PaymentTxCols,
        CompanyReportKind.MoneyDiary => MoneyDiaryCols,
        CompanyReportKind.CashBoxDeposits => CashDepositCols,
        CompanyReportKind.CashBoxWithdrawals => CashWithdrawalCols,
        CompanyReportKind.WalletTransactions => WalletTxCols,
        CompanyReportKind.ClientWalletTopUps => ClientTopUpCols,
        CompanyReportKind.WarehouseItems => WarehouseItemCols,
        CompanyReportKind.WarehouseMovements => WarehouseMovementCols,
        CompanyReportKind.MaterialPurchases => MaterialPurchaseCols,
        CompanyReportKind.MaterialSales => MaterialSalesCols,
        CompanyReportKind.ErpCustomers => ErpCustomerCols,
        CompanyReportKind.ErpSuppliers => ErpSupplierCols,
        CompanyReportKind.PayrollEmployees => PayrollEmployeeCols,
        CompanyReportKind.PayrollPayments => PayrollPaymentCols,
        CompanyReportKind.EmployeeTasks => EmployeeTaskCols,
        CompanyReportKind.RewardPenalties => RewardPenaltyCols,
        CompanyReportKind.ChartOfAccounts => ChartOfAccountCols,
        CompanyReportKind.JournalEntries => JournalEntryCols,
        _ => []
    };

    private static IReadOnlyList<string> DefaultKeysExtended(CompanyReportKind kind) => kind switch
    {
        CompanyReportKind.MaintenanceRequests => ["client", "type", "priority", "status", "date", "assigned"],
        CompanyReportKind.SpeedChangeRequests => ["client", "from", "to", "status", "date", "diff"],
        CompanyReportKind.RenewalRequests => ["client", "amount", "status", "requested", "point"],
        CompanyReportKind.InstallationInvoices => ["client", "kind", "status", "total", "paid", "remaining", "date"],
        CompanyReportKind.MaintenanceInvoices => ["client", "status", "gross", "commission", "net", "date"],
        CompanyReportKind.PaymentTransactions => ["client", "amount", "currency", "date", "receivedBy", "ref"],
        CompanyReportKind.MoneyDiary => ["type", "category", "amount", "currency", "date", "desc"],
        CompanyReportKind.CashBoxDeposits => ["amount", "currency", "date", "by", "notes"],
        CompanyReportKind.CashBoxWithdrawals => ["amount", "currency", "date", "by", "notes"],
        CompanyReportKind.WalletTransactions => ["type", "amount", "currency", "prev", "next", "date"],
        CompanyReportKind.ClientWalletTopUps => ["client", "amount", "status", "target", "date"],
        CompanyReportKind.WarehouseItems => ["name", "sku", "unit", "stock", "purchase", "retail", "status"],
        CompanyReportKind.WarehouseMovements => ["item", "type", "qty", "date", "notes"],
        CompanyReportKind.MaterialPurchases => ["date", "supplier", "total", "currency", "paid", "status"],
        CompanyReportKind.MaterialSales => ["date", "customer", "total", "currency", "paid", "status"],
        CompanyReportKind.ErpCustomers => ["name", "phone", "email", "address", "status", "created"],
        CompanyReportKind.ErpSuppliers => ["name", "phone", "email", "address", "status", "created"],
        CompanyReportKind.PayrollEmployees => ["name", "title", "phone", "type", "salary", "wallet", "status"],
        CompanyReportKind.PayrollPayments => ["employee", "period", "base", "bonus", "deduction", "net", "paid"],
        CompanyReportKind.EmployeeTasks => ["title", "assignee", "status", "priority", "due", "created"],
        CompanyReportKind.RewardPenalties => ["employee", "type", "amount", "reason", "status", "date"],
        CompanyReportKind.ChartOfAccounts => ["code", "name", "type", "parent", "status"],
        CompanyReportKind.JournalEntries => ["date", "desc", "ref", "status", "currency", "source"],
        _ => []
    };

    public static (string[] Headers, List<IReadOnlyList<string>> Rows) BuildMaintenanceRequests(
        IReadOnlyList<MaintenanceRequest> items, IEnumerable<string>? cols) =>
        BuildTable(CompanyReportKind.MaintenanceRequests, items, cols, MaintenanceRequestValue);

    public static (string[] Headers, List<IReadOnlyList<string>> Rows) BuildSpeedChangeRequests(
        IReadOnlyList<SpeedChangeRequest> items, IEnumerable<string>? cols) =>
        BuildTable(CompanyReportKind.SpeedChangeRequests, items, cols, SpeedChangeValue);

    public static (string[] Headers, List<IReadOnlyList<string>> Rows) BuildRenewalRequests(
        IReadOnlyList<CollectionPointRenewalRequest> items, IEnumerable<string>? cols) =>
        BuildTable(CompanyReportKind.RenewalRequests, items, cols, RenewalValue);

    public static (string[] Headers, List<IReadOnlyList<string>> Rows) BuildInstallationInvoices(
        IReadOnlyList<SubscriberInstallationInvoice> items, IEnumerable<string>? cols) =>
        BuildTable(CompanyReportKind.InstallationInvoices, items, cols, InstallationInvoiceValue);

    public static (string[] Headers, List<IReadOnlyList<string>> Rows) BuildMaintenanceInvoices(
        IReadOnlyList<MaintenanceInvoice> items, IEnumerable<string>? cols) =>
        BuildTable(CompanyReportKind.MaintenanceInvoices, items, cols, MaintenanceInvoiceValue);

    public static (string[] Headers, List<IReadOnlyList<string>> Rows) BuildPaymentTransactions(
        IReadOnlyList<PaymentTransaction> items, IEnumerable<string>? cols) =>
        BuildTable(CompanyReportKind.PaymentTransactions, items, cols, PaymentTxValue);

    public static (string[] Headers, List<IReadOnlyList<string>> Rows) BuildMoneyDiary(
        IReadOnlyList<MoneyDiaryEntry> items, IEnumerable<string>? cols) =>
        BuildTable(CompanyReportKind.MoneyDiary, items, cols, MoneyDiaryValue);

    public static (string[] Headers, List<IReadOnlyList<string>> Rows) BuildCashBoxDeposits(
        IReadOnlyList<CashBoxDeposit> items, IEnumerable<string>? cols) =>
        BuildTable(CompanyReportKind.CashBoxDeposits, items, cols, CashDepositValue);

    public static (string[] Headers, List<IReadOnlyList<string>> Rows) BuildCashBoxWithdrawals(
        IReadOnlyList<CashBoxWithdrawal> items, IEnumerable<string>? cols) =>
        BuildTable(CompanyReportKind.CashBoxWithdrawals, items, cols, CashWithdrawalValue);

    public static (string[] Headers, List<IReadOnlyList<string>> Rows) BuildWalletTransactions(
        IReadOnlyList<NetworkWalletTransaction> items, IEnumerable<string>? cols) =>
        BuildTable(CompanyReportKind.WalletTransactions, items, cols, WalletTxValue);

    public static (string[] Headers, List<IReadOnlyList<string>> Rows) BuildClientWalletTopUps(
        IReadOnlyList<ClientWalletTopUpRequest> items, IEnumerable<string>? cols) =>
        BuildTable(CompanyReportKind.ClientWalletTopUps, items, cols, ClientTopUpValue);

    public static (string[] Headers, List<IReadOnlyList<string>> Rows) BuildWarehouseItems(
        IReadOnlyList<(WarehouseItem Item, decimal Stock)> items, IEnumerable<string>? cols) =>
        BuildTable(CompanyReportKind.WarehouseItems, items, cols, WarehouseItemValue);

    public static (string[] Headers, List<IReadOnlyList<string>> Rows) BuildWarehouseMovements(
        IReadOnlyList<WarehouseMovement> items, IEnumerable<string>? cols) =>
        BuildTable(CompanyReportKind.WarehouseMovements, items, cols, WarehouseMovementValue);

    public static (string[] Headers, List<IReadOnlyList<string>> Rows) BuildMaterialPurchases(
        IReadOnlyList<MaterialPurchaseInvoice> items, IEnumerable<string>? cols) =>
        BuildTable(CompanyReportKind.MaterialPurchases, items, cols, MaterialPurchaseValue);

    public static (string[] Headers, List<IReadOnlyList<string>> Rows) BuildMaterialSales(
        IReadOnlyList<MaterialSalesInvoice> items, IEnumerable<string>? cols) =>
        BuildTable(CompanyReportKind.MaterialSales, items, cols, MaterialSalesValue);

    public static (string[] Headers, List<IReadOnlyList<string>> Rows) BuildErpCustomers(
        IReadOnlyList<ErpCustomer> items, IEnumerable<string>? cols) =>
        BuildTable(CompanyReportKind.ErpCustomers, items, cols, ErpCustomerValue);

    public static (string[] Headers, List<IReadOnlyList<string>> Rows) BuildErpSuppliers(
        IReadOnlyList<ErpSupplier> items, IEnumerable<string>? cols) =>
        BuildTable(CompanyReportKind.ErpSuppliers, items, cols, ErpSupplierValue);

    public static (string[] Headers, List<IReadOnlyList<string>> Rows) BuildPayrollEmployees(
        IReadOnlyList<PayrollEmployee> items, IEnumerable<string>? cols) =>
        BuildTable(CompanyReportKind.PayrollEmployees, items, cols, PayrollEmployeeValue);

    public static (string[] Headers, List<IReadOnlyList<string>> Rows) BuildPayrollPayments(
        IReadOnlyList<PayrollPayment> items, IEnumerable<string>? cols) =>
        BuildTable(CompanyReportKind.PayrollPayments, items, cols, PayrollPaymentValue);

    public static (string[] Headers, List<IReadOnlyList<string>> Rows) BuildEmployeeTasks(
        IReadOnlyList<CompanyEmployeeTask> items, IEnumerable<string>? cols) =>
        BuildTable(CompanyReportKind.EmployeeTasks, items, cols, EmployeeTaskValue);

    public static (string[] Headers, List<IReadOnlyList<string>> Rows) BuildRewardPenalties(
        IReadOnlyList<EmployeeRewardPenalty> items, IEnumerable<string>? cols) =>
        BuildTable(CompanyReportKind.RewardPenalties, items, cols, RewardPenaltyValue);

    public static (string[] Headers, List<IReadOnlyList<string>> Rows) BuildChartOfAccounts(
        IReadOnlyList<ChartOfAccount> items, IEnumerable<string>? cols) =>
        BuildTable(CompanyReportKind.ChartOfAccounts, items, cols, ChartOfAccountValue);

    public static (string[] Headers, List<IReadOnlyList<string>> Rows) BuildJournalEntries(
        IReadOnlyList<JournalEntry> items, IEnumerable<string>? cols) =>
        BuildTable(CompanyReportKind.JournalEntries, items, cols, JournalEntryValue);

    private static readonly IReadOnlyList<ReportColumnOption> MaintenanceRequestCols =
    [
        new("client", "المشترك"),
        new("type", "نوع العطل"),
        new("priority", "الأولوية"),
        new("status", "الحالة"),
        new("date", "تاريخ الطلب"),
        new("assigned", "المكلف"),
        new("phone", "هاتف التواصل"),
        new("address", "العنوان"),
        new("desc", "الوصف")
    ];

    private static readonly IReadOnlyList<ReportColumnOption> SpeedChangeCols =
    [
        new("client", "المشترك"),
        new("from", "الباقة الحالية"),
        new("to", "الباقة المطلوبة"),
        new("status", "الحالة"),
        new("date", "تاريخ الطلب"),
        new("diff", "فرق السعر"),
        new("reason", "السبب")
    ];

    private static readonly IReadOnlyList<ReportColumnOption> RenewalCols =
    [
        new("client", "المشترك"),
        new("network", "الشبكة"),
        new("amount", "المبلغ"),
        new("status", "الحالة"),
        new("requested", "تاريخ الطلب"),
        new("point", "نقطة التحصيل"),
        new("newExp", "الانتهاء الجديد")
    ];

    private static readonly IReadOnlyList<ReportColumnOption> InstallationInvoiceCols =
    [
        new("client", "المشترك"),
        new("kind", "النوع"),
        new("mode", "نمط اللاقط"),
        new("status", "الحالة"),
        new("total", "الإجمالي"),
        new("paid", "المدفوع"),
        new("remaining", "المتبقي"),
        new("date", "تاريخ الإنشاء"),
        new("network", "الشبكة")
    ];

    private static readonly IReadOnlyList<ReportColumnOption> MaintenanceInvoiceCols =
    [
        new("client", "المشترك"),
        new("status", "الحالة"),
        new("gross", "الإجمالي"),
        new("commission", "العمولة"),
        new("net", "صافي الشركة"),
        new("date", "تاريخ الإصدار"),
        new("fault", "العطل"),
        new("fix", "الإصلاح"),
        new("network", "الشبكة")
    ];

    private static readonly IReadOnlyList<ReportColumnOption> PaymentTxCols =
    [
        new("client", "المشترك"),
        new("amount", "المبلغ"),
        new("currency", "العملة"),
        new("date", "تاريخ التحصيل"),
        new("receivedBy", "المحصّل"),
        new("ref", "المرجع"),
        new("op", "نوع العملية"),
        new("notes", "ملاحظات"),
        new("network", "الشبكة")
    ];

    private static readonly IReadOnlyList<ReportColumnOption> MoneyDiaryCols =
    [
        new("type", "النوع"),
        new("category", "التصنيف"),
        new("amount", "المبلغ"),
        new("currency", "العملة"),
        new("date", "تاريخ القيد"),
        new("desc", "الوصف"),
        new("voided", "ملغى")
    ];

    private static readonly IReadOnlyList<ReportColumnOption> CashDepositCols =
    [
        new("amount", "المبلغ"),
        new("currency", "العملة"),
        new("date", "تاريخ الإيداع"),
        new("by", "بواسطة"),
        new("notes", "ملاحظات"),
        new("owner", "مالك الصندوق")
    ];

    private static readonly IReadOnlyList<ReportColumnOption> CashWithdrawalCols =
    [
        new("amount", "المبلغ"),
        new("currency", "العملة"),
        new("date", "تاريخ السحب"),
        new("by", "بواسطة"),
        new("notes", "ملاحظات"),
        new("owner", "مالك الصندوق")
    ];

    private static readonly IReadOnlyList<ReportColumnOption> WalletTxCols =
    [
        new("type", "نوع الحركة"),
        new("amount", "المبلغ"),
        new("currency", "العملة"),
        new("prev", "الرصيد قبل"),
        new("next", "الرصيد بعد"),
        new("date", "التاريخ"),
        new("notes", "ملاحظات"),
        new("by", "بواسطة")
    ];

    private static readonly IReadOnlyList<ReportColumnOption> ClientTopUpCols =
    [
        new("client", "المشترك"),
        new("amount", "المبلغ"),
        new("status", "الحالة"),
        new("target", "الجهة"),
        new("date", "تاريخ الطلب"),
        new("ref", "المرجع"),
        new("network", "الشبكة")
    ];

    private static readonly IReadOnlyList<ReportColumnOption> WarehouseItemCols =
    [
        new("name", "الصنف"),
        new("sku", "رمز SKU"),
        new("model", "الموديل"),
        new("unit", "الوحدة"),
        new("stock", "الرصيد الحالي"),
        new("purchase", "سعر الشراء"),
        new("wholesale", "سعر الجملة"),
        new("retail", "سعر المفرق"),
        new("status", "الحالة"),
        new("created", "تاريخ الإضافة")
    ];

    private static readonly IReadOnlyList<ReportColumnOption> WarehouseMovementCols =
    [
        new("item", "الصنف"),
        new("type", "نوع الحركة"),
        new("qty", "الكمية"),
        new("date", "التاريخ"),
        new("notes", "ملاحظات"),
        new("by", "بواسطة")
    ];

    private static readonly IReadOnlyList<ReportColumnOption> MaterialPurchaseCols =
    [
        new("date", "تاريخ الفاتورة"),
        new("supplier", "المورد"),
        new("total", "الإجمالي"),
        new("currency", "العملة"),
        new("paid", "مدفوعة"),
        new("status", "الحالة"),
        new("notes", "ملاحظات")
    ];

    private static readonly IReadOnlyList<ReportColumnOption> MaterialSalesCols =
    [
        new("date", "تاريخ الفاتورة"),
        new("customer", "العميل"),
        new("total", "الإجمالي"),
        new("currency", "العملة"),
        new("paid", "محصّلة"),
        new("status", "الحالة"),
        new("notes", "ملاحظات")
    ];

    private static readonly IReadOnlyList<ReportColumnOption> ErpCustomerCols =
    [
        new("name", "الاسم"),
        new("phone", "الهاتف"),
        new("email", "البريد"),
        new("address", "العنوان"),
        new("status", "الحالة"),
        new("created", "تاريخ الإضافة"),
        new("notes", "ملاحظات")
    ];

    private static readonly IReadOnlyList<ReportColumnOption> ErpSupplierCols =
    [
        new("name", "الاسم"),
        new("phone", "الهاتف"),
        new("email", "البريد"),
        new("address", "العنوان"),
        new("status", "الحالة"),
        new("created", "تاريخ الإضافة"),
        new("notes", "ملاحظات")
    ];

    private static readonly IReadOnlyList<ReportColumnOption> PayrollEmployeeCols =
    [
        new("name", "الاسم"),
        new("title", "المسمى الوظيفي"),
        new("phone", "الهاتف"),
        new("type", "نوع الدوام"),
        new("salary", "الراتب الشهري"),
        new("wallet", "رصيد المحفظة"),
        new("hire", "تاريخ التعيين"),
        new("status", "الحالة")
    ];

    private static readonly IReadOnlyList<ReportColumnOption> PayrollPaymentCols =
    [
        new("employee", "الموظف"),
        new("period", "الفترة"),
        new("base", "الأساس"),
        new("bonus", "مكافأة"),
        new("deduction", "حسم"),
        new("net", "الصافي"),
        new("paid", "مدفوعة"),
        new("paidAt", "تاريخ الدفع")
    ];

    private static readonly IReadOnlyList<ReportColumnOption> EmployeeTaskCols =
    [
        new("title", "المهمة"),
        new("assignee", "المكلف"),
        new("status", "الحالة"),
        new("priority", "الأولوية"),
        new("due", "الاستحقاق"),
        new("created", "تاريخ الإنشاء"),
        new("client", "المشترك"),
        new("completed", "تاريخ الإنجاز")
    ];

    private static readonly IReadOnlyList<ReportColumnOption> RewardPenaltyCols =
    [
        new("employee", "الموظف"),
        new("type", "النوع"),
        new("amount", "المبلغ"),
        new("currency", "العملة"),
        new("reason", "السبب"),
        new("status", "الحالة"),
        new("date", "تاريخ الإنشاء")
    ];

    private static readonly IReadOnlyList<ReportColumnOption> ChartOfAccountCols =
    [
        new("code", "الرمز"),
        new("name", "اسم الحساب"),
        new("type", "النوع"),
        new("parent", "الحساب الأب"),
        new("status", "الحالة"),
        new("created", "تاريخ الإضافة")
    ];

    private static readonly IReadOnlyList<ReportColumnOption> JournalEntryCols =
    [
        new("date", "تاريخ القيد"),
        new("desc", "الوصف"),
        new("ref", "المرجع"),
        new("status", "الحالة"),
        new("currency", "العملة"),
        new("source", "المصدر"),
        new("created", "تاريخ الإنشاء")
    ];

    private static string MaintenanceRequestValue(MaintenanceRequest x, string key) => key switch
    {
        "client" => x.Client?.Name ?? "",
        "type" => MaintenanceTypeAr(x.Type),
        "priority" => PriorityAr(x.Priority),
        "status" => MaintenanceStatusAr(x.Status),
        "date" => FmtDate(x.RequestDate),
        "assigned" => x.AssignedTo?.FullName ?? x.AssignedTo?.UserName ?? "",
        "phone" => x.ContactPhone ?? "",
        "address" => x.Address ?? "",
        "desc" => x.Description ?? "",
        _ => ""
    };

    private static string SpeedChangeValue(SpeedChangeRequest x, string key) => key switch
    {
        "client" => x.Client?.Name ?? "",
        "from" => x.CurrentProfile?.Name ?? "",
        "to" => x.RequestedProfile?.Name ?? "",
        "status" => SpeedStatusAr(x.Status),
        "date" => FmtDate(x.RequestDate),
        "diff" => x.PriceDifference?.ToString("N2", CultureInfo.InvariantCulture) ?? "",
        "reason" => x.Reason ?? "",
        _ => ""
    };

    private static string RenewalValue(CollectionPointRenewalRequest x, string key) => key switch
    {
        "client" => x.Client?.Name ?? "",
        "network" => x.Network?.Name ?? "",
        "amount" => x.Amount.ToString("N2", CultureInfo.InvariantCulture),
        "status" => RenewalStatusAr(x.Status),
        "requested" => FmtDate(x.RequestedAt),
        "point" => x.RequestedByUser?.FullName ?? x.RequestedByUser?.UserName ?? "",
        "newExp" => x.NewExpirationDate?.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture) ?? "",
        _ => ""
    };

    private static string InstallationInvoiceValue(SubscriberInstallationInvoice x, string key) => key switch
    {
        "client" => x.ClientName ?? x.Client?.Name ?? "",
        "kind" => x.Kind == SubscriberInstallationInvoiceKind.InitialSetup ? "تجهيز أولي" : "ترقية لاقط مشترك",
        "mode" => x.ReceiverMode == SubscriberReceiverMode.Private ? "خاص" : "مشترك",
        "status" => InstallationStatusAr(x.Status),
        "total" => x.TotalAmount.ToString("N2", CultureInfo.InvariantCulture),
        "paid" => x.PaidAmount.ToString("N2", CultureInfo.InvariantCulture),
        "remaining" => x.RemainingAmount.ToString("N2", CultureInfo.InvariantCulture),
        "date" => FmtDate(x.CreatedAt),
        "network" => x.Network?.Name ?? "",
        _ => ""
    };

    private static string MaintenanceInvoiceValue(MaintenanceInvoice x, string key) => key switch
    {
        "client" => x.Client?.Name ?? "",
        "status" => x.Status switch
        {
            MaintenanceInvoiceStatus.Pending => "معلّقة",
            MaintenanceInvoiceStatus.Paid => "مدفوعة",
            MaintenanceInvoiceStatus.Cancelled => "ملغاة",
            _ => x.Status.ToString()
        },
        "gross" => x.GrossAmount.ToString("N2", CultureInfo.InvariantCulture),
        "commission" => x.CommissionAmount.ToString("N2", CultureInfo.InvariantCulture),
        "net" => x.NetAmountToCompany.ToString("N2", CultureInfo.InvariantCulture),
        "date" => FmtDate(x.CreatedAt),
        "fault" => x.FaultExplanation ?? "",
        "fix" => x.FixExplanation ?? "",
        "network" => x.Network?.Name ?? "",
        _ => ""
    };

    private static string PaymentTxValue(PaymentTransaction x, string key) => key switch
    {
        "client" => x.Client?.Name ?? "",
        "amount" => x.PaymentAmount.ToString("N2", CultureInfo.InvariantCulture),
        "currency" => CurrencyHelper.GetSymbol(x.PaymentCurrency),
        "date" => FmtDate(x.PaymentDate),
        "receivedBy" => x.ReceivedByUser?.FullName ?? x.ReceivedByUser?.UserName ?? "",
        "ref" => x.ReferenceNumber ?? "",
        "op" => x.OperationType ?? "",
        "notes" => x.Notes ?? "",
        "network" => x.Network?.Name ?? "",
        _ => ""
    };

    private static string MoneyDiaryValue(MoneyDiaryEntry x, string key) => key switch
    {
        "type" => x.EntryType == MoneyDiaryEntryType.Income ? "إيراد" : "مصروف",
        "category" => x.CategoryKey ?? "",
        "amount" => x.Amount.ToString("N2", CultureInfo.InvariantCulture),
        "currency" => CurrencyHelper.GetSymbol(x.Currency),
        "date" => FmtDate(x.EntryDate),
        "desc" => x.Description ?? "",
        "voided" => x.IsVoided ? "نعم" : "لا",
        _ => ""
    };

    private static string CashDepositValue(CashBoxDeposit x, string key) => key switch
    {
        "amount" => x.Amount.ToString("N2", CultureInfo.InvariantCulture),
        "currency" => CurrencyHelper.GetSymbol(x.Currency),
        "date" => FmtDate(x.DepositedAt),
        "by" => x.DepositedByUser?.FullName ?? x.DepositedByUser?.UserName ?? "",
        "notes" => x.Notes ?? "",
        "owner" => CashOwnerLabel(x.CashBox),
        _ => ""
    };

    private static string CashWithdrawalValue(CashBoxWithdrawal x, string key) => key switch
    {
        "amount" => x.Amount.ToString("N2", CultureInfo.InvariantCulture),
        "currency" => CurrencyHelper.GetSymbol(x.Currency),
        "date" => FmtDate(x.WithdrawnAt),
        "by" => x.WithdrawnByUser?.FullName ?? x.WithdrawnByUser?.UserName ?? "",
        "notes" => x.Notes ?? "",
        "owner" => CashOwnerLabel(x.CashBox),
        _ => ""
    };

    private static string WalletTxValue(NetworkWalletTransaction x, string key) => key switch
    {
        "type" => WalletTypeAr(x.Type),
        "amount" => x.SignedAmount.ToString("N2", CultureInfo.InvariantCulture),
        "currency" => CurrencyHelper.GetSymbol(x.Currency),
        "prev" => x.PreviousBalance.ToString("N2", CultureInfo.InvariantCulture),
        "next" => x.NewBalance.ToString("N2", CultureInfo.InvariantCulture),
        "date" => FmtDate(x.CreatedAt),
        "notes" => x.Notes ?? "",
        "by" => x.CreatedByUser?.FullName ?? x.CreatedByUser?.UserName ?? "",
        _ => ""
    };

    private static string ClientTopUpValue(ClientWalletTopUpRequest x, string key) => key switch
    {
        "client" => x.Client?.Name ?? "",
        "amount" => x.Amount.ToString("N2", CultureInfo.InvariantCulture),
        "status" => ClientTopUpStatusAr(x.Status),
        "target" => x.RecipientTarget == ClientWalletTopUpRecipientTarget.CompanyManager ? "مدير الشركة" : "نقطة تحصيل",
        "date" => FmtDate(x.RequestedAt),
        "ref" => x.ReferenceNumber ?? "",
        "network" => x.Network?.Name ?? "",
        _ => ""
    };

    private static string WarehouseItemValue((WarehouseItem Item, decimal Stock) x, string key) => key switch
    {
        "name" => x.Item.Name ?? "",
        "sku" => x.Item.Sku ?? "",
        "model" => x.Item.ModelNumber ?? "",
        "unit" => x.Item.Unit ?? "",
        "stock" => x.Stock.ToString("N3", CultureInfo.InvariantCulture),
        "purchase" => x.Item.PurchasePrice?.ToString("N2", CultureInfo.InvariantCulture) ?? "",
        "wholesale" => x.Item.WholesalePrice?.ToString("N2", CultureInfo.InvariantCulture) ?? "",
        "retail" => x.Item.RetailPrice?.ToString("N2", CultureInfo.InvariantCulture) ?? "",
        "status" => x.Item.IsActive ? "نشط" : "متوقف",
        "created" => FmtDate(x.Item.CreatedAt),
        _ => ""
    };

    private static string WarehouseMovementValue(WarehouseMovement x, string key) => key switch
    {
        "item" => x.WarehouseItem?.Name ?? "",
        "type" => x.MovementType switch
        {
            WarehouseMovementType.In => "وارد",
            WarehouseMovementType.Out => "صادر",
            WarehouseMovementType.Adjustment => "تصحيح",
            _ => x.MovementType.ToString()
        },
        "qty" => x.Quantity.ToString("N3", CultureInfo.InvariantCulture),
        "date" => FmtDate(x.MovementDate),
        "notes" => x.Notes ?? "",
        "by" => x.CreatedByUser?.FullName ?? x.CreatedByUser?.UserName ?? "",
        _ => ""
    };

    private static string MaterialPurchaseValue(MaterialPurchaseInvoice x, string key) => key switch
    {
        "date" => FmtDate(x.InvoiceDate),
        "supplier" => x.ErpSupplier?.Name ?? x.SupplierName ?? "",
        "total" => x.TotalAmount.ToString("N2", CultureInfo.InvariantCulture),
        "currency" => CurrencyHelper.GetSymbol(x.Currency),
        "paid" => x.IsPaid ? "نعم" : "لا",
        "status" => x.IsCancelled ? "ملغاة" : "سارية",
        "notes" => x.Notes ?? "",
        _ => ""
    };

    private static string MaterialSalesValue(MaterialSalesInvoice x, string key) => key switch
    {
        "date" => FmtDate(x.InvoiceDate),
        "customer" => x.ErpCustomer?.Name ?? x.CustomerName ?? "",
        "total" => x.TotalAmount.ToString("N2", CultureInfo.InvariantCulture),
        "currency" => CurrencyHelper.GetSymbol(x.Currency),
        "paid" => x.IsPaid ? "نعم" : "لا",
        "status" => x.IsCancelled ? "ملغاة" : "سارية",
        "notes" => x.Notes ?? "",
        _ => ""
    };

    private static string ErpCustomerValue(ErpCustomer x, string key) => key switch
    {
        "name" => x.Name ?? "",
        "phone" => x.Phone ?? "",
        "email" => x.Email ?? "",
        "address" => x.Address ?? "",
        "status" => x.IsActive ? "نشط" : "متوقف",
        "created" => FmtDate(x.CreatedAt),
        "notes" => x.Notes ?? "",
        _ => ""
    };

    private static string ErpSupplierValue(ErpSupplier x, string key) => key switch
    {
        "name" => x.Name ?? "",
        "phone" => x.Phone ?? "",
        "email" => x.Email ?? "",
        "address" => x.Address ?? "",
        "status" => x.IsActive ? "نشط" : "متوقف",
        "created" => FmtDate(x.CreatedAt),
        "notes" => x.Notes ?? "",
        _ => ""
    };

    private static string PayrollEmployeeValue(PayrollEmployee x, string key) => key switch
    {
        "name" => x.FullName ?? "",
        "title" => x.JobTitle ?? "",
        "phone" => x.Phone ?? "",
        "type" => x.EmploymentType == PayrollEmploymentType.FullTime ? "دوام كامل" : "دوام جزئي",
        "salary" => x.MonthlySalary.ToString("N2", CultureInfo.InvariantCulture),
        "wallet" => x.WalletBalance.ToString("N2", CultureInfo.InvariantCulture),
        "hire" => x.HireDate?.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture) ?? "",
        "status" => x.IsActive ? "نشط" : "متوقف",
        _ => ""
    };

    private static string PayrollPaymentValue(PayrollPayment x, string key) => key switch
    {
        "employee" => x.PayrollEmployee?.FullName ?? "",
        "period" => $"{x.Year}/{x.Month:D2}",
        "base" => x.BaseAmount.ToString("N2", CultureInfo.InvariantCulture),
        "bonus" => x.Bonus.ToString("N2", CultureInfo.InvariantCulture),
        "deduction" => x.Deduction.ToString("N2", CultureInfo.InvariantCulture),
        "net" => x.NetAmount.ToString("N2", CultureInfo.InvariantCulture),
        "paid" => x.IsPaid ? "نعم" : "لا",
        "paidAt" => x.PaidAt.HasValue ? FmtDate(x.PaidAt.Value) : "",
        _ => ""
    };

    private static string EmployeeTaskValue(CompanyEmployeeTask x, string key) => key switch
    {
        "title" => x.Title ?? "",
        "assignee" => x.AssignedToUser?.FullName ?? x.AssignedToUser?.UserName ?? "",
        "status" => TaskStatusAr(x.Status),
        "priority" => TaskPriorityAr(x.Priority),
        "due" => x.DueDate?.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture) ?? "",
        "created" => FmtDate(x.CreatedAt),
        "client" => x.Client?.Name ?? "",
        "completed" => x.CompletedAt.HasValue ? FmtDate(x.CompletedAt.Value) : "",
        _ => ""
    };

    private static string RewardPenaltyValue(EmployeeRewardPenalty x, string key) => key switch
    {
        "employee" => x.PayrollEmployee?.FullName ?? "",
        "type" => x.Type == EmployeeRewardPenaltyType.Reward ? "مكافأة" : "عقوبة",
        "amount" => x.Amount.ToString("N2", CultureInfo.InvariantCulture),
        "currency" => CurrencyHelper.GetSymbol(x.Currency),
        "reason" => x.Reason ?? "",
        "status" => RewardStatusAr(x.Status),
        "date" => FmtDate(x.CreatedAt),
        _ => ""
    };

    private static string ChartOfAccountValue(ChartOfAccount x, string key) => key switch
    {
        "code" => x.Code ?? "",
        "name" => x.Name ?? "",
        "type" => AccountTypeAr(x.AccountType),
        "parent" => x.ParentAccount?.Name ?? "",
        "status" => x.IsActive ? "نشط" : "متوقف",
        "created" => FmtDate(x.CreatedAt),
        _ => ""
    };

    private static string JournalEntryValue(JournalEntry x, string key) => key switch
    {
        "date" => FmtDate(x.EntryDate),
        "desc" => x.Description ?? "",
        "ref" => x.ReferenceNumber ?? "",
        "status" => x.Status switch
        {
            JournalEntryStatus.Draft => "مسودة",
            JournalEntryStatus.Posted => "مرحّل",
            JournalEntryStatus.Cancelled => "ملغى",
            _ => x.Status.ToString()
        },
        "currency" => CurrencyHelper.GetSymbol(x.Currency),
        "source" => x.SourceType.ToString(),
        "created" => FmtDate(x.CreatedAt),
        _ => ""
    };

    private static string FmtDate(DateTime dt) =>
        dt.ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture);

    private static string CashOwnerLabel(CashBox? box) =>
        box == null
            ? ""
            : box.OwnerType switch
            {
                CashBoxOwnerType.Network => $"شبكة #{box.OwnerId}",
                CashBoxOwnerType.CollectionPoint => $"نقطة تحصيل #{box.OwnerId}",
                CashBoxOwnerType.SystemAdmin => "مدير النظام",
                _ => box.OwnerType.ToString()
            };

    private static string MaintenanceTypeAr(MaintenanceType t) => t switch
    {
        MaintenanceType.ServiceOutage => "انقطاع الخدمة",
        MaintenanceType.SlowConnection => "بطء الاتصال",
        MaintenanceType.RouterIssue => "مشكلة راوتر",
        MaintenanceType.CableIssue => "مشكلة كابلات",
        MaintenanceType.ConfigurationIssue => "مشكلة تكوين",
        MaintenanceType.TechnicianVisit => "زيارة فنية",
        MaintenanceType.Other => "أخرى",
        MaintenanceType.ReceiverReplacement => "تغيير لاقط",
        MaintenanceType.CableReplacement => "تغيير كبل",
        MaintenanceType.Rg45ConnectorReplacement => "تغيير موصلات RG45",
        MaintenanceType.RouterSettingsChange => "تغيير إعدادات راوتر",
        MaintenanceType.RouterPasswordChange => "تغيير كلمة سر راوتر",
        MaintenanceType.PoeChange => "تغيير POE",
        _ => t.ToString()
    };

    private static string PriorityAr(RequestPriority p) => p switch
    {
        RequestPriority.Low => "منخفضة",
        RequestPriority.Normal => "عادية",
        RequestPriority.High => "عالية",
        RequestPriority.Urgent => "عاجلة",
        _ => p.ToString()
    };

    private static string MaintenanceStatusAr(MaintenanceRequestStatus s) => s switch
    {
        MaintenanceRequestStatus.Pending => "قيد الانتظار",
        MaintenanceRequestStatus.Accepted => "مقبول",
        MaintenanceRequestStatus.InProgress => "قيد التنفيذ",
        MaintenanceRequestStatus.Completed => "مكتمل",
        MaintenanceRequestStatus.Rejected => "مرفوض",
        _ => s.ToString()
    };

    private static string SpeedStatusAr(SpeedChangeRequestStatus s) => s switch
    {
        SpeedChangeRequestStatus.Pending => "قيد الانتظار",
        SpeedChangeRequestStatus.Approved => "موافق عليه",
        SpeedChangeRequestStatus.Rejected => "مرفوض",
        SpeedChangeRequestStatus.Implemented => "منفّذ",
        SpeedChangeRequestStatus.Cancelled => "ملغى",
        _ => s.ToString()
    };

    private static string RenewalStatusAr(CollectionPointRenewalStatus s) => s switch
    {
        CollectionPointRenewalStatus.Pending => "قيد الانتظار",
        CollectionPointRenewalStatus.Approved => "مقبول",
        CollectionPointRenewalStatus.Rejected => "مرفوض",
        _ => s.ToString()
    };

    private static string InstallationStatusAr(SubscriberInstallationInvoiceStatus s) => s switch
    {
        SubscriberInstallationInvoiceStatus.Draft => "مسودة",
        SubscriberInstallationInvoiceStatus.PendingWalletPayment => "بانتظار الدفع",
        SubscriberInstallationInvoiceStatus.PartiallyPaid => "مدفوعة جزئياً",
        SubscriberInstallationInvoiceStatus.Paid => "مدفوعة",
        SubscriberInstallationInvoiceStatus.Cancelled => "ملغاة",
        SubscriberInstallationInvoiceStatus.Finalized => "مثبّتة",
        _ => s.ToString()
    };

    private static string ClientTopUpStatusAr(ClientWalletTopUpRequestStatus s) => s switch
    {
        ClientWalletTopUpRequestStatus.Pending => "قيد الانتظار",
        ClientWalletTopUpRequestStatus.Approved => "مقبول",
        ClientWalletTopUpRequestStatus.Rejected => "مرفوض",
        ClientWalletTopUpRequestStatus.Cancelled => "ملغى",
        _ => s.ToString()
    };

    private static string WalletTypeAr(NetworkWalletTransactionType t) => t switch
    {
        NetworkWalletTransactionType.TopUp => "تغذية",
        NetworkWalletTransactionType.ServiceCharge => "خصم خدمة",
        NetworkWalletTransactionType.Refund => "استرداد",
        NetworkWalletTransactionType.Adjustment => "تسوية",
        NetworkWalletTransactionType.CollectionCommission => "عمولة تحصيل",
        NetworkWalletTransactionType.MaintenanceRevenue => "إيراد صيانة",
        NetworkWalletTransactionType.SubscriptionCollectedRevenue => "إيراد اشتراك",
        NetworkWalletTransactionType.MaterialPurchasePayment => "دفع شراء مواد",
        NetworkWalletTransactionType.MaterialPurchaseRefund => "استرداد شراء مواد",
        NetworkWalletTransactionType.MaterialSaleReceipt => "تحصيل بيع مواد",
        NetworkWalletTransactionType.MaterialSaleRefund => "عكس بيع مواد",
        NetworkWalletTransactionType.WalletFundedFromCashBox => "تغذية من الصندوق",
        _ => t.ToString()
    };

    private static string TaskStatusAr(CompanyEmployeeTaskStatus s) => s switch
    {
        CompanyEmployeeTaskStatus.Pending => "قيد الانتظار",
        CompanyEmployeeTaskStatus.InProgress => "قيد التنفيذ",
        CompanyEmployeeTaskStatus.Completed => "مكتملة",
        CompanyEmployeeTaskStatus.Cancelled => "ملغاة",
        _ => s.ToString()
    };

    private static string TaskPriorityAr(CompanyEmployeeTaskPriority p) => p switch
    {
        CompanyEmployeeTaskPriority.Low => "منخفضة",
        CompanyEmployeeTaskPriority.Normal => "عادية",
        CompanyEmployeeTaskPriority.High => "عالية",
        CompanyEmployeeTaskPriority.Urgent => "عاجلة",
        _ => p.ToString()
    };

    private static string RewardStatusAr(EmployeeRewardPenaltyStatus s) => s switch
    {
        EmployeeRewardPenaltyStatus.Pending => "قيد الانتظار",
        EmployeeRewardPenaltyStatus.Approved => "معتمدة",
        EmployeeRewardPenaltyStatus.Rejected => "مرفوضة",
        EmployeeRewardPenaltyStatus.AppliedToPayroll => "مطبّقة على الراتب",
        _ => s.ToString()
    };

    private static string AccountTypeAr(ChartOfAccountType t) => t switch
    {
        ChartOfAccountType.Asset => "أصول",
        ChartOfAccountType.Liability => "التزامات",
        ChartOfAccountType.Equity => "حقوق ملكية",
        ChartOfAccountType.Revenue => "إيرادات",
        ChartOfAccountType.Expense => "مصروفات",
        _ => t.ToString()
    };
}
