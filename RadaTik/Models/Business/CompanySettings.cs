using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using RadaTik.Models;

namespace RadaTik.Models.Business;

/// <summary>إعدادات ملكية/توزيع/زكاة معتمدة لكل شركة (شبكة أم).</summary>
public class CompanySettings
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    [Required]
    public int CompanyNetworkId { get; set; }

    public CompanyOwnershipType OwnershipType { get; set; } = CompanyOwnershipType.Sole;

    public bool SetupCompleted { get; set; }

    public DateTime? SetupCompletedAtUtc { get; set; }

    /// <summary>نسبة عمولة التوزيع قبل حصص الشركاء (0–100).</summary>
    [Column(TypeName = "decimal(9,4)")]
    public decimal DistributionFeePercent { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    [MaxLength(450)]
    public string? UpdatedByUserId { get; set; }

    /// <summary>مفاتيح خطوات معالج الإطلاق التي تخطّاها المدير (مفصولة بفاصلة).</summary>
    [MaxLength(250)]
    public string? LaunchWizardSkippedSteps { get; set; }

    /// <summary>تفعيل مسار دفع شام كاش الذكي (Pilot) للمشتركين.</summary>
    public bool SmartPayEnabled { get; set; }

    /// <summary>سياسة توزيع المبلغ بعد اعتماد الدفعة.</summary>
    public SmartPayAllocationPolicy SmartPayAllocationPolicy { get; set; } =
        SmartPayAllocationPolicy.AutoAllocate;

    /// <summary>مدة صلاحية نية الدفع بالدقائق.</summary>
    [Range(5, 24 * 60)]
    public int SmartIntentTtlMinutes { get; set; } = 60;

    /// <summary>
    /// عند تأخر المشترك أكثر من شهر: شهر واحد فقط، أو تسديد المتأخرات ثم التمديد بعددها من تاريخ الصلاحية.
    /// </summary>
    public OverdueRenewalPolicy OverdueRenewalPolicy { get; set; } =
        OverdueRenewalPolicy.PayArrears;

    /// <summary>توحيد يوم انتهاء الاشتراك لجميع المشتركين (مثل يوم 6 من كل شهر).</summary>
    public bool UnifiedSubscriptionEndDayEnabled { get; set; }

    /// <summary>رقم اليوم في الشهر (1–31). الأيام الأطول تُقصّ لآخر يوم في الأشهر القصيرة.</summary>
    [Range(1, 31)]
    public int? UnifiedSubscriptionEndDay { get; set; }

    /// <summary>ساعة الانتهاء الموحّدة (0–23). الافتراضي 23 إن تُرك فارغاً مع التفعيل.</summary>
    [Range(0, 23)]
    public int? UnifiedSubscriptionEndHour { get; set; }

    /// <summary>دقيقة الانتهاء الموحّدة (0–59). الافتراضي 59 إن تُركت فارغة مع التفعيل.</summary>
    [Range(0, 59)]
    public int? UnifiedSubscriptionEndMinute { get; set; }

    public virtual Network? CompanyNetwork { get; set; }
    public virtual ApplicationUser? UpdatedByUser { get; set; }
}
