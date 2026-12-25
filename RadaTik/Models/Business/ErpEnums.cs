namespace RadaTik.Models.Business;

public enum CompanyEmployeeTaskStatus
{
    Pending = 1,
    InProgress = 2,
    Completed = 3,
    Cancelled = 4
}

public enum CompanyEmployeeTaskPriority
{
    Low = 1,
    Normal = 2,
    High = 3,
    Urgent = 4
}

public enum EmployeeRewardPenaltyType
{
    Reward = 1,
    Penalty = 2
}

public enum EmployeeRewardPenaltyStatus
{
    Pending = 1,
    Approved = 2,
    Rejected = 3,
    AppliedToPayroll = 4
}

public enum ChartOfAccountType
{
    Asset = 1,
    Liability = 2,
    Equity = 3,
    Revenue = 4,
    Expense = 5
}

public enum JournalEntryStatus
{
    Draft = 1,
    Posted = 2,
    Cancelled = 3
}

/// <summary>مصدر القيد التلقائي. None للقيود اليدوية.</summary>
public enum JournalSourceType
{
    None = 0,
    MaterialPurchase = 1,
    MaterialSales = 2,
    MaterialPurchaseAccrual = 3,
    MaterialSalesAccrual = 4,
    MaterialSalesCogs = 5,
    SubscriptionCollected = 6,
    CollectionCommission = 7,
    MaintenanceRevenue = 8,
    InstallationRevenue = 9,
    PayrollPayment = 10,
    /// <summary>تسوية ذمم دائنة عند دفع فاتورة شراء كانت غير مدفوعة.</summary>
    MaterialPurchasePayment = 11,
    /// <summary>تسوية ذمم مدينة عند تحصيل فاتورة بيع كانت غير مدفوعة.</summary>
    MaterialSalesPayment = 12,
    /// <summary>تسوية مخزون من جرد أو حركة يدوية.</summary>
    WarehouseAdjustment = 13,
    /// <summary>مخصص زكاة عند إقفال الفترة.</summary>
    ZakatProvision = 14,
    /// <summary>قيد دفتر مال يدوي مزامَن مع الصندوق.</summary>
    MoneyDiary = 15,
    /// <summary>قيد افتتاحي لرأس مال الشركة عند التهيئة الأولى.</summary>
    OpeningCapital = 16
}
