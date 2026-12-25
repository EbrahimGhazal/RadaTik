namespace RadaTik.Security;

/// <summary>
/// Centralized feature keys (Entitlements) used for paid/optional modules.
/// Values are persisted in DB (NetworkFeatures.Key), so avoid renaming keys.
/// </summary>
public static class FeatureKeys
{
    // Company Admin / Network modules
    public const string Networks = "Networks";
    public const string MikroTikServers = "MikroTikServers";

    /// <summary>توليد سكربتات RouterOS وتعليمات التنفيذ — بلا اتصال بالراوتر.</summary>
    public const string MikroTikProgramming = "MikroTikProgramming";
    public const string Profiles = "Profiles";
    public const string Users = "Users";
    public const string CollectionPoints = "CollectionPoints";

    // Shared modules (also used by employees/clients depending on roles)
    public const string Clients = "Clients";
    public const string Sectors = "Sectors";
    public const string Receivers = "Receivers";
    public const string Requests = "Requests";
    public const string PasswordResets = "PasswordResets";

    /// <summary>وحدة التقارير (اشتراك الشركة — يُفعّل تبويب التقارير).</summary>
    public const string Reports = "Reports";

    /// <summary>سعر خصم كل عملية توليد/تصدير تقرير (يُعرّفه مدير النظام فقط — لا يظهر كاشتراك للشركة).</summary>
    public const string ReportsExport = "ReportsExport";

    /// <summary>عمولة تحصيل من العملاء كنسبة من المبلغ (إعدادات النظام — لا تُعرض كاشتراك اختياري للشركة).</summary>
    public const string CollectionCommission = "CollectionCommission";

    /// <summary>عمولة فواتير الصيانة (ثابت أو نسبة) — إعداد نظام.</summary>
    public const string MaintenanceCommission = "MaintenanceCommission";

    /// <summary>أجور النقل الثابتة لفاتورة الصيانة — إعداد نظام.</summary>
    public const string MaintenanceTransportFee = "MaintenanceTransportFee";

    /// <summary>
    /// نسبة الضريبة المئوية المطبقة على سعر البروفايل (إعداد نظام مستقل، غير مرتبط برسوم إضافة السرعة/البروفايل).
    /// </summary>
    public const string ProfilePriceTax = "ProfilePriceTax";

    /// <summary>مستودع الشركة — أصناف وحركات جرد (منفصل عن المحفظة والصندوق).</summary>
    public const string Warehouse = "Warehouse";

    /// <summary>دفتر الإيراد والمصروف — تتبع بسيط للدخل والمصروف اليومي.</summary>
    public const string MoneyDiary = "MoneyDiary";

    /// <summary>رواتب الموظفين — سجل مستقل عن المحاسبة الإلكترونية للنظام.</summary>
    public const string Payroll = "Payroll";

    /// <summary>نظام ERP متكامل — مهام، مكافآت، عملاء/موردين، محاسبة.</summary>
    public const string Erp = "Erp";

    /// <summary>عمولة المنصة عند تغذية محفظة الموظف من محفظة الشركة (ثابت لكل عملية أو نسبة).</summary>
    public const string PayrollWalletTransferCommission = "PayrollWalletTransferCommission";

    // موظفو AI — مفتاح لكل دور: AiAgent{RoleName} (انظر AiAgentFeatureCatalog)
    public const string AiAgentReception = "AiAgentReception";
    public const string AiAgentFaults = "AiAgentFaults";
    public const string AiAgentSubscriptions = "AiAgentSubscriptions";
    public const string AiAgentCollection = "AiAgentCollection";
    public const string AiAgentInternalCopilot = "AiAgentInternalCopilot";
    public const string AiAgentAccountant = "AiAgentAccountant";
    public const string AiAgentAttendance = "AiAgentAttendance";
    public const string AiAgentWarehouse = "AiAgentWarehouse";
    public const string AiAgentWarehouseStaff = "AiAgentWarehouseStaff";
    public const string AiAgentSalesManager = "AiAgentSalesManager";
    public const string AiAgentSalesStaff = "AiAgentSalesStaff";
    public const string AiAgentPurchasingManager = "AiAgentPurchasingManager";
    public const string AiAgentPurchasingStaff = "AiAgentPurchasingStaff";
    public const string AiAgentSocialMedia = "AiAgentSocialMedia";
    public const string AiAgentAdvertising = "AiAgentAdvertising";
    public const string AiAgentDevelopment = "AiAgentDevelopment";
    public const string AiAgentDevelopmentStaff = "AiAgentDevelopmentStaff";
    public const string AiAgentCybersecurityLead = "AiAgentCybersecurityLead";
    public const string AiAgentCybersecurityAnalyst = "AiAgentCybersecurityAnalyst";
    public const string AiAgentHumanResources = "AiAgentHumanResources";
    public const string AiAgentTechnicalLead = "AiAgentTechnicalLead";
    public const string AiAgentTechnicalAnalyst = "AiAgentTechnicalAnalyst";
    public const string AiAgentStudiesLead = "AiAgentStudiesLead";
    public const string AiAgentStudiesTrainer = "AiAgentStudiesTrainer";
    public const string AiAgentMikroTikScriptLead = "AiAgentMikroTikScriptLead";
    public const string AiAgentMikroTikScriptReviewer = "AiAgentMikroTikScriptReviewer";
}

