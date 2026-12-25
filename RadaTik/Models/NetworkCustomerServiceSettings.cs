using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace RadaTik.Models;

public enum AiEmployeeGender : byte
{
    [Display(Name = "ذكر")]
    Male = 0,

    [Display(Name = "أنثى")]
    Female = 1
}

/// <summary>وحدة مدة الانقطاع قبل التواصل الاستباقي.</summary>
public enum OfflineThresholdUnit : byte
{
    [Display(Name = "ساعة")]
    Hour = 0,

    [Display(Name = "يوم")]
    Day = 1,

    [Display(Name = "شهر")]
    Month = 2
}

/// <summary>إعدادات مساعد خدمة العملاء لكل شبكة شركة رئيسية.</summary>
public sealed class NetworkCustomerServiceSettings
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    public int NetworkId { get; set; }

    [ForeignKey(nameof(NetworkId))]
    public Network? Network { get; set; }

    [Display(Name = "تفعيل التوعية الاستباقية للمنقطعين")]
    public bool ProactiveOfflineEnabled { get; set; }

    /// <summary>قيمة مدة الانقطاع قبل التواصل (مع الوحدة).</summary>
    [Range(1, 720)]
    [Display(Name = "مدة الانقطاع قبل التواصل")]
    public int OfflineThresholdValue { get; set; } = 24;

    [Display(Name = "وحدة المدة")]
    public OfflineThresholdUnit OfflineThresholdUnit { get; set; } = OfflineThresholdUnit.Hour;

    /// <summary>حد الأيام القديم للتوافق مع المسارات القديمة — يُزامَن من القيمة+الوحدة عند الحفظ.</summary>
    [Range(1, 30)]
    [Display(Name = "أيام الانقطاع")]
    public int OfflineThresholdDays { get; set; } = 1;

    /// <summary>بداية نافذة التواصل الاستباقي (ساعة دمشق 0–23). افتراضي 9.</summary>
    [Range(0, 23)]
    [Display(Name = "بداية نافذة التواصل")]
    public int OfflineOutreachStartLocal { get; set; } = 9;

    /// <summary>نهاية نافذة التواصل الاستباقي (ساعة دمشق 0–23، غير شاملة). افتراضي 21.</summary>
    [Range(0, 23)]
    [Display(Name = "نهاية نافذة التواصل")]
    public int OfflineOutreachEndLocal { get; set; } = 21;

    [Display(Name = "فتح محادثة تلقائية")]
    public bool CreateConversationOnOffline { get; set; } = true;

    [Display(Name = "تنبيه الموظفين داخل التطبيق")]
    public bool NotifyStaffOnOffline { get; set; } = true;

    [Display(Name = "إرسال رسالة واتساب/تيليغرام للمشترك")]
    public bool NotifyClientOnOffline { get; set; }

    [Display(Name = "تفعيل الملخص اليومي لمدير الشبكة")]
    public bool DailySummaryEnabled { get; set; } = true;

    /// <summary>ساعة بتوقيت دمشق (0–23) لإرسال الملخص — يحدّدها مدير الشبكة.</summary>
    [Range(0, 23)]
    [Display(Name = "ساعة إرسال الملخص")]
    public int DailySummaryHourLocal { get; set; } = 8;

    /// <summary>دقيقة بتوقيت دمشق (0–59) لإرسال الملخص.</summary>
    [Range(0, 59)]
    [Display(Name = "دقيقة إرسال الملخص")]
    public int DailySummaryMinuteLocal { get; set; }

    [Display(Name = "إرسال ردود المحادثة عبر تيليغرام عند التوفر")]
    public bool OutboundTelegramEnabled { get; set; }

    [Display(Name = "إرسال ردود المحادثة عبر واتساب عند التوفر")]
    public bool OutboundWhatsAppEnabled { get; set; }

    [Display(Name = "تفعيل موظف AI للرد على العملاء")]
    public bool AiEmployeeEnabled { get; set; }

    [Display(Name = "رد تلقائي على تيليغرام/واتساب")]
    public bool AiAutoReplyOnChannels { get; set; } = true;

    [Display(Name = "اسم موظف AI")]
    [StringLength(80)]
    public string AiDisplayName { get; set; } = "موظف خدمة العملاء";

    [Display(Name = "جنس موظف AI")]
    public AiEmployeeGender AiGender { get; set; } = AiEmployeeGender.Female;

    /// <summary>رقم واتساب الشركة الذي يظهر للعملاء / يُرسل منه (حسب بوابة الإرسال).</summary>
    [Display(Name = "رقم واتساب موظف AI")]
    [StringLength(32)]
    public string? AiWhatsAppFromNumber { get; set; }

    [Display(Name = "إرسال ردود صوتية على واتساب")]
    public bool AiVoiceRepliesEnabled { get; set; }

    /// <summary>تسجيل صوت في محادثة الصندوق → تفريغ نصي + رد AI صوتي.</summary>
    [Display(Name = "المحادثة الصوتية داخل الصندوق")]
    public bool AiVoiceChatEnabled { get; set; }

    /// <summary>مفتاح API (OpenAI أو متوافق). فارغ = استخدام المفتاح العام من إعدادات السيرفر.</summary>
    [StringLength(1024)]
    [Display(Name = "مفتاح API")]
    public string? AiApiKey { get; set; }

    [StringLength(300)]
    [Display(Name = "عنوان API")]
    public string? AiApiBaseUrl { get; set; }

    [StringLength(80)]
    [Display(Name = "النموذج")]
    public string? AiModel { get; set; }

    /// <summary>داخل الدوام: احفظ رد AI كمسودة نظام بدل الإرسال الخارجي التلقائي.</summary>
    [Display(Name = "وضع المسودة للموظف (داخل الدوام)")]
    public bool AiDraftModeEnabled { get; set; }

    /// <summary>إن فُعّل: الرد التلقائي على القنوات فقط خارج ساعات الدوام.</summary>
    [Display(Name = "رد تلقائي خارج الدوام فقط")]
    public bool AiAfterHoursOnlyAutoReply { get; set; }

    /// <summary>بداية الدوام المحلي (0–23).</summary>
    [Range(0, 23)]
    [Display(Name = "بداية الدوام")]
    public int AiBusinessHoursStartLocal { get; set; } = 9;

    /// <summary>نهاية الدوام المحلي (0–23). إن كانت أقل من البداية يُفترض عبور منتصف الليل.</summary>
    [Range(0, 23)]
    [Display(Name = "نهاية الدوام")]
    public int AiBusinessHoursEndLocal { get; set; } = 17;

    /// <summary>آخر يوم (UTC date) أُرسل فيه الملخص — لمنع التكرار.</summary>
    [Column(TypeName = "date")]
    public DateTime? LastDailySummaryUtcDate { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
