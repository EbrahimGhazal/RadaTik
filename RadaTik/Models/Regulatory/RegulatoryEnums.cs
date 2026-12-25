namespace RadaTik.Models.Regulatory;

/// <summary>نوع المورد الخاضع لسياسة إفصاح الهيئة الناظمة.</summary>
public enum RegulatoryResourceType
{
    Sector = 1,
    Server = 2,
    Client = 3,
    Employee = 4,

    /// <summary>سيرفر يُستخدم كمصدر لمشتركي الإفصاح (ClientsScope = ByServers).</summary>
    ClientServer = 5
}

/// <summary>نطاق العرض لمورد معيّن.</summary>
public enum RegulatoryScopeMode
{
    /// <summary>لا يُعرض شيء من هذا النوع.</summary>
    None = 0,

    /// <summary>كل موارد الشركة من هذا النوع.</summary>
    All = 1,

    /// <summary>قائمة محددة فقط.</summary>
    Selected = 2,

    /// <summary>المشتركون التابعون لسيرفرات محددة.</summary>
    ByServers = 3
}
