using RadaTik.Models;

namespace RadaTik.Services.CustomerService;

/// <summary>تنظيم موظفي AI ضمن أقسام: رئيس قسم + موظفون تابعون.</summary>
public static class CustomerServiceAiOrg
{
    public static CustomerServiceAiDepartment DepartmentOf(CustomerServiceAiAgentRole role) =>
        role switch
        {
            CustomerServiceAiAgentRole.Reception
                or CustomerServiceAiAgentRole.Faults
                or CustomerServiceAiAgentRole.Subscriptions
                or CustomerServiceAiAgentRole.Collection => CustomerServiceAiDepartment.CustomerService,

            CustomerServiceAiAgentRole.SalesManager
                or CustomerServiceAiAgentRole.SalesStaff => CustomerServiceAiDepartment.Sales,

            CustomerServiceAiAgentRole.PurchasingManager
                or CustomerServiceAiAgentRole.PurchasingStaff => CustomerServiceAiDepartment.Purchasing,

            CustomerServiceAiAgentRole.Accountant => CustomerServiceAiDepartment.Finance,

            CustomerServiceAiAgentRole.HumanResources
                or CustomerServiceAiAgentRole.Attendance => CustomerServiceAiDepartment.HumanResources,

            CustomerServiceAiAgentRole.Warehouse
                or CustomerServiceAiAgentRole.WarehouseStaff => CustomerServiceAiDepartment.Warehouse,

            CustomerServiceAiAgentRole.Advertising
                or CustomerServiceAiAgentRole.SocialMedia => CustomerServiceAiDepartment.Marketing,

            CustomerServiceAiAgentRole.Development
                or CustomerServiceAiAgentRole.DevelopmentStaff => CustomerServiceAiDepartment.Development,

            CustomerServiceAiAgentRole.CybersecurityLead
                or CustomerServiceAiAgentRole.CybersecurityAnalyst => CustomerServiceAiDepartment.Cybersecurity,

            CustomerServiceAiAgentRole.TechnicalLead
                or CustomerServiceAiAgentRole.TechnicalAnalyst => CustomerServiceAiDepartment.Technical,

            CustomerServiceAiAgentRole.StudiesLead
                or CustomerServiceAiAgentRole.StudiesTrainer => CustomerServiceAiDepartment.Studies,

            CustomerServiceAiAgentRole.MikroTikScriptLead
                or CustomerServiceAiAgentRole.MikroTikScriptReviewer => CustomerServiceAiDepartment.TechnicalSolutions,

            CustomerServiceAiAgentRole.InternalCopilot => CustomerServiceAiDepartment.Internal,

            _ => CustomerServiceAiDepartment.CustomerService
        };

    public static bool IsDepartmentLead(CustomerServiceAiAgentRole role) =>
        role is CustomerServiceAiAgentRole.Reception
            or CustomerServiceAiAgentRole.SalesManager
            or CustomerServiceAiAgentRole.PurchasingManager
            or CustomerServiceAiAgentRole.Accountant
            or CustomerServiceAiAgentRole.HumanResources
            or CustomerServiceAiAgentRole.Warehouse
            or CustomerServiceAiAgentRole.Advertising
            or CustomerServiceAiAgentRole.Development
            or CustomerServiceAiAgentRole.CybersecurityLead
            or CustomerServiceAiAgentRole.TechnicalLead
            or CustomerServiceAiAgentRole.StudiesLead
            or CustomerServiceAiAgentRole.MikroTikScriptLead
            or CustomerServiceAiAgentRole.InternalCopilot;

    public static string DepartmentLabelArabic(CustomerServiceAiDepartment dept) =>
        dept switch
        {
            CustomerServiceAiDepartment.CustomerService => "خدمة العملاء",
            CustomerServiceAiDepartment.Sales => "المبيعات",
            CustomerServiceAiDepartment.Purchasing => "المشتريات",
            CustomerServiceAiDepartment.Finance => "المالية",
            CustomerServiceAiDepartment.HumanResources => "الموارد البشرية",
            CustomerServiceAiDepartment.Warehouse => "المستودع",
            CustomerServiceAiDepartment.Marketing => "التسويق",
            CustomerServiceAiDepartment.Development => "التطوير",
            CustomerServiceAiDepartment.Cybersecurity => "الأمن السيبراني",
            CustomerServiceAiDepartment.Technical => "التقني",
            CustomerServiceAiDepartment.Studies => "الدراسات والتدريب",
            CustomerServiceAiDepartment.TechnicalSolutions => "الحلول التقنية",
            CustomerServiceAiDepartment.Internal => "المساعد الداخلي",
            _ => dept.ToString()
        };

    public static string DepartmentMissionArabic(CustomerServiceAiDepartment dept) =>
        dept switch
        {
            CustomerServiceAiDepartment.CustomerService =>
                "استقبال العملاء وتشخيص الأعطال والاشتراكات والتحصيل.",
            CustomerServiceAiDepartment.Sales =>
                "عروض الباقات والفرص البيعية وإغلاق التعاقدات المقترحة للمراجعة.",
            CustomerServiceAiDepartment.Purchasing =>
                "طلبات الشراء والموردين ومسودات أوامر الشراء.",
            CustomerServiceAiDepartment.Finance =>
                "المحاسبة والإيرادات والمصروفات دون اعتماد صرف نهائي.",
            CustomerServiceAiDepartment.HumanResources =>
                "التوظيف والعقود والإجازات والدوام وسياسات العمل.",
            CustomerServiceAiDepartment.Warehouse =>
                "المخزون وصرف/إدخال المواد للمراجعة البشرية.",
            CustomerServiceAiDepartment.Marketing =>
                "المحتوى والإعلانات ومسودات المنشورات دون نشر تلقائي.",
            CustomerServiceAiDepartment.Development =>
                "جمع المتطلبات التقنية وتشخيص المشاكل وتحويل التنفيذ لمطور بشري.",
            CustomerServiceAiDepartment.Cybersecurity =>
                "مراقبة الهجمات والثغرات والتنبيهات اللحظية والتقارير الأمنية.",
            CustomerServiceAiDepartment.Technical =>
                "مراقبة ترافك المشترك والشركة، تنبيهات السرعة، وتقارير يومية/أسبوعية/شهرية مع عتبات الأبراج.",
            CustomerServiceAiDepartment.Studies =>
                "دراسة النشاط التشغيلي داخل النظام، تدريب موظفي AI، وتقارير يومية لكل قسم مع توصيات تحسين.",
            CustomerServiceAiDepartment.TechnicalSolutions =>
                "حلول RouterBOARD/MikroTik: تحليل طلب المدير وإعداد سكربت RouterOS للمراجعة والنسخ اليدوي في Winbox فقط — بلا تنفيذ تلقائي.",
            CustomerServiceAiDepartment.Internal =>
                "مساعد داخلي للموظف البشري فقط.",
            _ => ""
        };

    public static int DepartmentSortOrder(CustomerServiceAiDepartment dept) => (int)dept;

    public static IReadOnlyList<CustomerServiceAiDepartment> AllDepartments { get; } =
    [
        CustomerServiceAiDepartment.CustomerService,
        CustomerServiceAiDepartment.Technical,
        CustomerServiceAiDepartment.TechnicalSolutions,
        CustomerServiceAiDepartment.Studies,
        CustomerServiceAiDepartment.Cybersecurity,
        CustomerServiceAiDepartment.Sales,
        CustomerServiceAiDepartment.Purchasing,
        CustomerServiceAiDepartment.Finance,
        CustomerServiceAiDepartment.HumanResources,
        CustomerServiceAiDepartment.Warehouse,
        CustomerServiceAiDepartment.Marketing,
        CustomerServiceAiDepartment.Development,
        CustomerServiceAiDepartment.Internal
    ];

    public static IReadOnlyList<IGrouping<CustomerServiceAiDepartment, NetworkCustomerServiceAiAgent>>
        GroupAgents(IEnumerable<NetworkCustomerServiceAiAgent> agents)
    {
        Dictionary<CustomerServiceAiDepartment, int> order = AllDepartments
            .Select((d, i) => (d, i))
            .ToDictionary(x => x.d, x => x.i);

        return agents
            .GroupBy(a => DepartmentOf(a.Role))
            .OrderBy(g => order.TryGetValue(g.Key, out int i) ? i : 99)
            .ThenBy(g => DepartmentSortOrder(g.Key))
            .ToList();
    }

    public static IEnumerable<NetworkCustomerServiceAiAgent> OrderWithinDepartment(
        IEnumerable<NetworkCustomerServiceAiAgent> agents) =>
        agents
            .OrderByDescending(a => IsDepartmentLead(a.Role))
            .ThenBy(a => a.SortOrder)
            .ThenBy(a => a.Id);
}
