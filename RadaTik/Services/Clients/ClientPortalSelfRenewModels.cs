namespace RadaTik.Services.Clients;

public enum ClientPortalSelfRenewStatus
{
    Success,
    NotFound,
    InvalidPrice,
    RenewalBlocked,
    InsufficientBalance,
    MissingNetwork,
    MissingActor,
    CommissionFailed,
    Error
}

public sealed class ClientPortalSelfRenewCommand
{
    public required int ClientId { get; init; }
    public required string ActorUserId { get; init; }

    /// <summary>ملاحظة اختيارية على حركة الدفع (مثل انضمام لعرض أسعار).</summary>
    public string? Notes { get; init; }

    /// <summary>بادئة رقم المرجع إن وُجدت (مثلاً OFFERJOIN).</summary>
    public string? ReferencePrefix { get; init; }

    /// <summary>مرجع دفع ثابت لمنع الخصم المزدوج (idempotency).</summary>
    public string? ExactReferenceNumber { get; init; }

    /// <summary>مبلغ ثابت للخصم (لقطة عرض) بدل إعادة التسعير.</summary>
    public decimal? FixedAmountDue { get; init; }

    /// <summary>وسم PaymentTransaction.OperationType (افتراضي SelfRenewal).</summary>
    public string? OperationType { get; init; }

    /// <summary>
    /// عند true لا تُخصم عمولة التحصيل من محفظة الشركة (مثلاً Gross-up على فاتورة شام كاش API).
    /// ما زال يُسجَّل إيداع إيراد التحصيل إن لم يُقيَّد مسبقاً — هنا نتخطى المسار كاملاً
    /// لأن التسوية API قيّدت صافي الشركة مسبقاً.
    /// </summary>
    public bool SkipCollectionCommissionCharge { get; init; }
}

public sealed class ClientPortalSelfRenewOutcome
{
    public ClientPortalSelfRenewStatus Status { get; init; }
    public string? Message { get; init; }
    public bool RedirectToMaintenanceInvoices { get; init; }
    public bool RedirectToRenewSubscription { get; init; }

    public string? PaymentReference { get; init; }
    public decimal? AmountDebited { get; init; }

    /// <summary>true عند نجاح تفعيل/مزامنة مايكروتيك ضمن التجديد.</summary>
    public bool MikroTikSynced { get; init; }

    public bool IsRenewedThisMonth { get; init; }

    public static ClientPortalSelfRenewOutcome Success(
        string message,
        string? paymentReference = null,
        decimal? amountDebited = null,
        bool mikroTikSynced = false,
        bool renewedThisMonth = false) =>
        new()
        {
            Status = ClientPortalSelfRenewStatus.Success,
            Message = message,
            PaymentReference = paymentReference,
            AmountDebited = amountDebited,
            MikroTikSynced = mikroTikSynced,
            IsRenewedThisMonth = renewedThisMonth
        };

    public static ClientPortalSelfRenewOutcome Fail(
        ClientPortalSelfRenewStatus status,
        string message,
        bool maintenance = false,
        bool renewPage = true) =>
        new()
        {
            Status = status,
            Message = message,
            RedirectToMaintenanceInvoices = maintenance,
            RedirectToRenewSubscription = renewPage && !maintenance
        };
}
