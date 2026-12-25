using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace RadaTik.Models;

/// <summary>دور موظف AI ضمن فريق خدمة العملاء للشركة.</summary>
public enum CustomerServiceAiAgentRole : byte
{
    [Display(Name = "الاستقبال")]
    Reception = 0,

    [Display(Name = "الأعطال")]
    Faults = 1,

    [Display(Name = "الاشتراكات")]
    Subscriptions = 2,

    [Display(Name = "التحصيل")]
    Collection = 3,

    /// <summary>مساعد داخلي للموظف — لا يظهر للعميل.</summary>
    [Display(Name = "مساعد داخلي")]
    InternalCopilot = 4,

    [Display(Name = "محاسب")]
    Accountant = 5,

    [Display(Name = "مراقب دوام")]
    Attendance = 6,

    [Display(Name = "أمين مستودع")]
    Warehouse = 7,

    [Display(Name = "مدير المبيعات")]
    SalesManager = 8,

    [Display(Name = "موظف مبيعات")]
    SalesStaff = 9,

    [Display(Name = "مدير المشتريات")]
    PurchasingManager = 10,

    [Display(Name = "موظف مشتريات")]
    PurchasingStaff = 11,

    [Display(Name = "سوشال ميديا")]
    SocialMedia = 12,

    [Display(Name = "إعلانات")]
    Advertising = 13,

    [Display(Name = "التطوير")]
    Development = 14,

    [Display(Name = "مسؤول أمن سيبراني")]
    CybersecurityLead = 15,

    [Display(Name = "محلل أمن سيبراني")]
    CybersecurityAnalyst = 16,

    [Display(Name = "موارد بشرية")]
    HumanResources = 17,

    [Display(Name = "موظف مستودع")]
    WarehouseStaff = 18,

    [Display(Name = "موظف تطوير")]
    DevelopmentStaff = 19,

    [Display(Name = "رئيس القسم التقني")]
    TechnicalLead = 20,

    [Display(Name = "محلل ترافك تقني")]
    TechnicalAnalyst = 21,

    [Display(Name = "رئيس قسم الدراسات")]
    StudiesLead = 22,

    [Display(Name = "مدرب دراسات")]
    StudiesTrainer = 23,

    [Display(Name = "رئيس الحلول التقنية MikroTik")]
    MikroTikScriptLead = 24,

    [Display(Name = "مراجع سكربت MikroTik")]
    MikroTikScriptReviewer = 25
}

/// <summary>أقسام تنظيم موظفي AI (رئيس قسم + تابعون).</summary>
public enum CustomerServiceAiDepartment : byte
{
    [Display(Name = "خدمة العملاء")]
    CustomerService = 0,

    [Display(Name = "المبيعات")]
    Sales = 1,

    [Display(Name = "المشتريات")]
    Purchasing = 2,

    [Display(Name = "المالية")]
    Finance = 3,

    [Display(Name = "الموارد البشرية")]
    HumanResources = 4,

    [Display(Name = "المستودع")]
    Warehouse = 5,

    [Display(Name = "التسويق")]
    Marketing = 6,

    [Display(Name = "التطوير")]
    Development = 7,

    [Display(Name = "الأمن السيبراني")]
    Cybersecurity = 8,

    [Display(Name = "التقني")]
    Technical = 9,

    [Display(Name = "المساعد الداخلي")]
    Internal = 10,

    [Display(Name = "الدراسات والتدريب")]
    Studies = 11,

    [Display(Name = "الحلول التقنية")]
    TechnicalSolutions = 12
}

[Flags]
public enum CustomerServiceAiAllowedActions : ushort
{
    None = 0,
    Reply = 1,
    CreateTicket = 2,
    Handoff = 4,
    /// <summary>إنشاء مسودة منشور سوشال (نص + صورة) دون نشر تلقائي.</summary>
    CreateSocialPost = 8,
    /// <summary>إحالة المحادثة لدور AI زميل داخل الفريق.</summary>
    ReferPeer = 16,
    /// <summary>نشر تقرير تقني (ترافك/أبراج) مع مخططات من العيّنات الحية.</summary>
    PublishTechnicalReport = 32,
    /// <summary>نشر تقرير دراسات يومي للأقسام (نشاط تشغيلي + توصيات تدريب).</summary>
    PublishStudyReport = 64,
    /// <summary>إعداد مسودة سكربت RouterOS للنسخ اليدوي في Winbox.</summary>
    DraftMikroTikScript = 128,
    /// <summary>مراجعة مسودة سكربت MikroTik واعتمادها أو طلب تعديلات.</summary>
    ReviewMikroTikScript = 256,
    AllCustomerFacing = Reply | CreateTicket | Handoff | ReferPeer
}

public enum CustomerServiceIntentCategory : byte
{
    General = 0,
    Outage = 1,
    Renewal = 2,
    Slow = 3,
    CreateTicket = 4,
    SpeedChange = 5,
    RequestStatus = 6,
    Handoff = 7,
    Collection = 8,
    Accounting = 9,
    Attendance = 10,
    Warehouse = 11,
    Sales = 12,
    Purchasing = 13,
    SocialMedia = 14,
    Advertising = 15,
    Development = 16,
    Cybersecurity = 17,
    HumanResources = 18,
    Technical = 19,
    Studies = 20,
    MikroTikScript = 21
}

public enum CustomerServicePriority : byte
{
    Normal = 0,
    Elevated = 1,
    Urgent = 2
}

/// <summary>موظف AI واحد ضمن فريق الشبكة (دور + صلاحيات أدوات).</summary>
public sealed class NetworkCustomerServiceAiAgent
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    public int NetworkId { get; set; }

    public CustomerServiceAiAgentRole Role { get; set; }

    [Required]
    [StringLength(80)]
    public string DisplayName { get; set; } = string.Empty;

    public AiEmployeeGender Gender { get; set; } = AiEmployeeGender.Female;

    public bool IsEnabled { get; set; } = true;

    [StringLength(2000)]
    public string? SystemPromptOverride { get; set; }

    public CustomerServiceAiAllowedActions AllowedActions { get; set; }
        = CustomerServiceAiAllowedActions.AllCustomerFacing;

    public int SortOrder { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    [ForeignKey(nameof(NetworkId))]
    [ValidateNever]
    public Network? Network { get; set; }
}

/// <summary>بند معرفة خاص بالشركة يُحقن في سياق موظف AI.</summary>
public sealed class NetworkCustomerServiceKnowledgeEntry
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    public int NetworkId { get; set; }

    [Required]
    [StringLength(160)]
    public string Title { get; set; } = string.Empty;

    [Required]
    [StringLength(4000)]
    public string Body { get; set; } = string.Empty;

    [StringLength(200)]
    public string? Tags { get; set; }

    public bool IsEnabled { get; set; } = true;

    public int SortOrder { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    [ForeignKey(nameof(NetworkId))]
    [ValidateNever]
    public Network? Network { get; set; }
}

/// <summary>مؤشرات يومية لاستخدام موظف AI لكل شبكة شركة.</summary>
public sealed class CustomerServiceAiMetricsDaily
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    public int NetworkId { get; set; }

    [Column(TypeName = "date")]
    public DateTime DayUtc { get; set; }

    public int AiReplies { get; set; }

    public int Handoffs { get; set; }

    public int TicketsCreated { get; set; }

    public int DraftsSaved { get; set; }

    public int CopilotSuggestions { get; set; }

    public int Referrals { get; set; }

    [ForeignKey(nameof(NetworkId))]
    [ValidateNever]
    public Network? Network { get; set; }
}
