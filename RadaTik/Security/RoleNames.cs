namespace RadaTik.Security;

/// <summary>
/// Centralized role names to avoid string duplication and typos.
/// Keep legacy roles for backward compatibility during migration.
/// </summary>
public static class RoleNames
{
    public const string SystemAdministrator = "SystemAdministrator";

    /// <summary>
    /// Company admin (network administrator).
    /// </summary>
    public const string NetworkAdministrator = "NetworkAdministrator";

    /// <summary>
    /// Employee tied to a specific company/network.
    /// </summary>
    public const string CompanyEmployee = "CompanyEmployee";

    /// <summary>
    /// موظف دعم النظام / NOC — يستخدم واجهة مدير النظام بنفس صلاحيات التشغيل.
    /// </summary>
    public const string SystemEmployee = "SystemEmployee";

    /// <summary>
    /// مدير النظام أو موظف النظام (NOC).
    /// </summary>
    public const string SystemAdministratorFamily = "SystemAdministrator,SystemEmployee";

    public const string CollectionPoint = "CollectionPoint";
    public const string Client = "Client";

    /// <summary>
    /// حساب الهيئة الناظمة للاتصالات والبريد — قراءة فقط ضمن سياسة إفصاح الشركة.
    /// </summary>
    public const string RegulatoryViewer = "RegulatoryViewer";

    /// <summary>
    /// Legacy role used in the current app. Kept temporarily to avoid breaking existing accounts.
    /// Treat as CompanyEmployee until migration is completed.
    /// </summary>
    public const string EmployeeLegacy = "Employee";

    /// <summary>
    /// مدير الشركة أو مدير النظام — وصول تشغيلي كامل لوحدات الإدارة (الاشتراكات تبقى لمدير الشركة).
    /// </summary>
    public const string NetworkOrSystemAdministrator = "NetworkAdministrator,SystemAdministrator";
}

