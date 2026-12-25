namespace RadaTik.Services.Payments.ShamCash;

/// <summary>
/// إعدادات شام كاش E-Pay. المفاتيح تُحمَّل من User Secrets / متغيرات البيئة فقط — لا تُرفع إلى Git.
/// </summary>
public sealed class ShamCashEpayOptions
{
    public const string SectionName = "ShamCashEpay";

    public bool Enabled { get; set; }

    /// <summary>Staging أو Production.</summary>
    public string Environment { get; set; } = "Staging";

    public string BaseUrl { get; set; } = ShamCashEpayApiContract.DefaultStagingBaseUrl;

    public string AgentKey { get; set; } = string.Empty;

    /// <summary>Base64 لـ 32 بايت AES.</summary>
    public string SecretKey { get; set; } = string.Empty;

    public string CallbackPath { get; set; } = "/api/webhooks/shamcash";

    public string RedirectPath { get; set; } = "/pay/shamcash/return";

    /// <summary>مستخدم النظام لتسجيل التسوية الآلية عند غياب منشئ النية.</summary>
    public string SettlementActorUserId { get; set; } = string.Empty;

    /// <summary>Pilot: حصر التحصيل API على شبكة شركة واحدة حتى الموافقة الخطية.</summary>
    public int? PilotSingleCompanyNetworkId { get; set; }

    /// <summary>true عند وجود موافقة شام كاش الخطية للتحصيل متعدد الشركات.</summary>
    public bool WrittenMultiCompanyApprovalOnFile { get; set; }

    public int TokenTtlSeconds { get; set; } = ShamCashEpayApiContract.DefaultTokenTtlSeconds;

    public int ClockSkewSeconds { get; set; } = ShamCashEpayApiContract.DefaultClockSkewSeconds;

    public int HttpTimeoutSeconds { get; set; } = 30;

    public bool IsConfigured =>
        Enabled &&
        !string.IsNullOrWhiteSpace(BaseUrl) &&
        !string.IsNullOrWhiteSpace(AgentKey) &&
        !string.IsNullOrWhiteSpace(SecretKey);

    public bool IsStaging =>
        string.Equals(Environment, "Staging", StringComparison.OrdinalIgnoreCase);
}
