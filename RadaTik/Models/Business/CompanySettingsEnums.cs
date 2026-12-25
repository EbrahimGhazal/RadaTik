namespace RadaTik.Models.Business;

public enum CompanyOwnershipType
{
    Sole = 1,
    MultiPartner = 2
}

public enum CompanyZakatBasis
{
    FixedAmount = 1,
    PercentOfNetProfit = 2
}

public enum CompanyZakatFrequency
{
    Monthly = 1,
    Yearly = 2
}

public enum CompanySettingsChangeStatus
{
    Pending = 1,
    Approved = 2,
    Rejected = 3,
    Cancelled = 4
}

public enum CompanySettingsApprovalDecision
{
    Pending = 1,
    Approved = 2,
    Rejected = 3
}

/// <summary>
/// سياسة تجديد المشترك عند التأخر أكثر من شهر.
/// </summary>
public enum OverdueRenewalPolicy
{
    /// <summary>تجديد لمدة شهر واحد فقط (بدون إلزام بدفع الأشهر السابقة).</summary>
    OneMonthOnly = 1,

    /// <summary>التجديد بعد تسديد الأشهر السابقة (المتأخرات) كاملة.</summary>
    PayArrears = 2
}
