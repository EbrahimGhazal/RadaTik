using RadaTik.Models;

namespace RadaTik.Security;

/// <summary>
/// خريطة أدوار موظفي AI ↔ مفاتيح الميزات القابلة للتسعير والاشتراك (نفس نمط وحدات الشركة).
/// </summary>
public static class AiAgentFeatureCatalog
{
    public const string Category = "موظفو AI";

    public sealed record Definition(
        CustomerServiceAiAgentRole Role,
        string FeatureKey,
        string DisplayName,
        string Description);

    public static string ToFeatureKey(CustomerServiceAiAgentRole role) =>
        "AiAgent" + role;

    public static bool TryParseRole(string featureKey, out CustomerServiceAiAgentRole role)
    {
        role = default;
        if (string.IsNullOrWhiteSpace(featureKey)
            || !featureKey.StartsWith("AiAgent", StringComparison.Ordinal))
        {
            return false;
        }

        string name = featureKey["AiAgent".Length..];
        return Enum.TryParse(name, ignoreCase: false, out role)
               && Enum.IsDefined(typeof(CustomerServiceAiAgentRole), role);
    }

    public static bool IsAiAgentFeatureKey(string? featureKey) =>
        !string.IsNullOrWhiteSpace(featureKey)
        && featureKey.StartsWith("AiAgent", StringComparison.Ordinal);

    public static readonly IReadOnlyList<Definition> All = BuildAll();

    public static IReadOnlyDictionary<string, Definition> ByFeatureKey { get; } =
        All.ToDictionary(d => d.FeatureKey, StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyDictionary<CustomerServiceAiAgentRole, Definition> ByRole { get; } =
        All.ToDictionary(d => d.Role);

    private static IReadOnlyList<Definition> BuildAll()
    {
        CustomerServiceAiAgentRole[] roles = Enum.GetValues<CustomerServiceAiAgentRole>();
        List<Definition> list = new(roles.Length);
        foreach (CustomerServiceAiAgentRole role in roles)
        {
            list.Add(new Definition(
                role,
                ToFeatureKey(role),
                "موظف AI — " + RoleDisplayName(role),
                RoleDescription(role)));
        }

        return list;
    }

    private static string RoleDisplayName(CustomerServiceAiAgentRole role) => role switch
    {
        CustomerServiceAiAgentRole.Reception => "رئيس خدمة العملاء",
        CustomerServiceAiAgentRole.Faults => "فني أعطال",
        CustomerServiceAiAgentRole.Subscriptions => "موظف اشتراكات",
        CustomerServiceAiAgentRole.Collection => "موظف تحصيل",
        CustomerServiceAiAgentRole.InternalCopilot => "مساعد داخلي",
        CustomerServiceAiAgentRole.Accountant => "رئيس المالية",
        CustomerServiceAiAgentRole.Attendance => "مراقب دوام",
        CustomerServiceAiAgentRole.Warehouse => "رئيس المستودع",
        CustomerServiceAiAgentRole.WarehouseStaff => "موظف مستودع",
        CustomerServiceAiAgentRole.SalesManager => "مدير المبيعات",
        CustomerServiceAiAgentRole.SalesStaff => "موظف مبيعات",
        CustomerServiceAiAgentRole.PurchasingManager => "مدير المشتريات",
        CustomerServiceAiAgentRole.PurchasingStaff => "موظف مشتريات",
        CustomerServiceAiAgentRole.SocialMedia => "موظف سوشال",
        CustomerServiceAiAgentRole.Advertising => "مدير التسويق",
        CustomerServiceAiAgentRole.Development => "رئيس التطوير",
        CustomerServiceAiAgentRole.DevelopmentStaff => "موظف تطوير",
        CustomerServiceAiAgentRole.CybersecurityLead => "رئيس الأمن السيبراني",
        CustomerServiceAiAgentRole.CybersecurityAnalyst => "محلل أمن سيبراني",
        CustomerServiceAiAgentRole.HumanResources => "مدير الموارد البشرية",
        CustomerServiceAiAgentRole.TechnicalLead => "رئيس القسم التقني",
        CustomerServiceAiAgentRole.TechnicalAnalyst => "محلل ترافك",
        CustomerServiceAiAgentRole.StudiesLead => "رئيس قسم الدراسات",
        CustomerServiceAiAgentRole.StudiesTrainer => "مدرب دراسات",
        CustomerServiceAiAgentRole.MikroTikScriptLead => "رئيس الحلول التقنية",
        CustomerServiceAiAgentRole.MikroTikScriptReviewer => "مراجع سكربت MikroTik",
        _ => role.ToString()
    };

    private static string RoleDescription(CustomerServiceAiAgentRole role) => role switch
    {
        CustomerServiceAiAgentRole.Reception =>
            "تفعيل دور رئيس خدمة العملاء (AI): استقبال الاستفسارات والتوزيع على الفريق.",
        CustomerServiceAiAgentRole.Faults =>
            "تفعيل دور فني الأعطال (AI): تشخيص الانقطاع والبطء وفتح طلبات الصيانة.",
        CustomerServiceAiAgentRole.Subscriptions =>
            "تفعيل دور موظف الاشتراكات (AI): شرح حالة الاشتراك والتجديد من البطاقة.",
        CustomerServiceAiAgentRole.Collection =>
            "تفعيل دور موظف التحصيل (AI): التذكير بالاستحقاق وتوجيه نقاط التحصيل.",
        CustomerServiceAiAgentRole.InternalCopilot =>
            "تفعيل المساعد الداخلي (AI): اقتراح ردود للموظف البشري دون مخاطبة العميل مباشرة.",
        CustomerServiceAiAgentRole.Accountant =>
            "تفعيل دور رئيس المالية (AI): توضيح القيود والإيرادات من المعرفة المعتمدة.",
        CustomerServiceAiAgentRole.Attendance =>
            "تفعيل دور مراقب الدوام (AI): إجابات عن الحضور والإجازات حسب سياسات الشركة.",
        CustomerServiceAiAgentRole.Warehouse =>
            "تفعيل دور رئيس المستودع (AI): استعلام المخزون وإجراءات الصرف/الإدخال.",
        CustomerServiceAiAgentRole.WarehouseStaff =>
            "تفعيل دور موظف المستودع (AI): دعم عمليات الجرد والصرف اليومية.",
        CustomerServiceAiAgentRole.SalesManager =>
            "تفعيل دور مدير المبيعات (AI): متابعة الفرص والعروض ضمن المعرفة المعتمدة.",
        CustomerServiceAiAgentRole.SalesStaff =>
            "تفعيل دور موظف المبيعات (AI): الرد على استفسارات البيع والتوجيه.",
        CustomerServiceAiAgentRole.PurchasingManager =>
            "تفعيل دور مدير المشتريات (AI): متابعة طلبات الشراء والموردين.",
        CustomerServiceAiAgentRole.PurchasingStaff =>
            "تفعيل دور موظف المشتريات (AI): دعم إجراءات الشراء اليومية.",
        CustomerServiceAiAgentRole.SocialMedia =>
            "تفعيل دور موظف السوشال (AI): صياغة منشورات ومتابعة القنوات.",
        CustomerServiceAiAgentRole.Advertising =>
            "تفعيل دور مدير التسويق (AI): اقتراح حملات ورسائل ترويجية.",
        CustomerServiceAiAgentRole.Development =>
            "تفعيل دور رئيس التطوير (AI): متابعة طلبات التحسين والتطوير.",
        CustomerServiceAiAgentRole.DevelopmentStaff =>
            "تفعيل دور موظف التطوير (AI): دعم مهام التطوير اليومية.",
        CustomerServiceAiAgentRole.CybersecurityLead =>
            "تفعيل دور رئيس الأمن السيبراني (AI): توجيه سياسات الأمان والاستجابة.",
        CustomerServiceAiAgentRole.CybersecurityAnalyst =>
            "تفعيل دور محلل الأمن السيبراني (AI): تحليل البلاغات الأمنية.",
        CustomerServiceAiAgentRole.HumanResources =>
            "تفعيل دور مدير الموارد البشرية (AI): إجابات سياسات التوظيف والدوام.",
        CustomerServiceAiAgentRole.TechnicalLead =>
            "تفعيل دور رئيس القسم التقني (AI): إشراف تقني وتقارير الترافك.",
        CustomerServiceAiAgentRole.TechnicalAnalyst =>
            "تفعيل دور محلل الترافك (AI): تحليل الاستخدام والأداء الشبكي.",
        CustomerServiceAiAgentRole.StudiesLead =>
            "تفعيل دور رئيس الدراسات (AI): إعداد الدراسات والتقارير التدريبية.",
        CustomerServiceAiAgentRole.StudiesTrainer =>
            "تفعيل دور مدرب الدراسات (AI): دعم التدريب والمعرفة الداخلية.",
        CustomerServiceAiAgentRole.MikroTikScriptLead =>
            "تفعيل دور رئيس الحلول التقنية (AI): صياغة حلول وسكربتات MikroTik.",
        CustomerServiceAiAgentRole.MikroTikScriptReviewer =>
            "تفعيل دور مراجع سكربت MikroTik (AI): مراجعة المسودات التقنية.",
        _ => "تفعيل دور موظف AI للشركة."
    };

    public static FeatureCatalog.FeatureDefinition ToFeatureDefinition(Definition def) =>
        new(def.FeatureKey, def.DisplayName, Category, def.Description, DefaultEnabled: false);
}
