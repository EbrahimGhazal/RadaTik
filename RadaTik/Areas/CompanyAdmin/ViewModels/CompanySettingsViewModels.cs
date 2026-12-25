using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;
using RadaTik.Models;
using RadaTik.Models.Business;

namespace RadaTik.Areas.CompanyAdmin.ViewModels;

public sealed class CompanyPartnerInputModel
{
    [Display(Name = "معرف المستخدم")]
    public string? UserId { get; set; }

    [Display(Name = "اسم المستخدم أو البريد")]
    public string? UserLoginOrEmail { get; set; }

    [Display(Name = "الاسم الظاهر")]
    [MaxLength(150)]
    public string? DisplayName { get; set; }

    [Display(Name = "الحصة %")]
    [Range(0.01, 100)]
    public decimal SharePercent { get; set; }

    public bool IsFounder { get; set; }
}

public sealed class CompanyPartnerCandidateViewModel
{
    public string UserId { get; set; } = string.Empty;
    public string UserName { get; set; } = string.Empty;
    public string DisplayLabel { get; set; } = string.Empty;
}

public sealed class CreateCompanyPartnerAccountRequest
{
    public string? FullName { get; set; }
    public string? UserName { get; set; }
    public string? Email { get; set; }
    public string? PhoneNumber { get; set; }
    public string? Password { get; set; }
    public string? ConfirmPassword { get; set; }
}

public sealed class CompanySettingsFormViewModel
{
    public string CompanyName { get; set; } = string.Empty;
    public bool IsInitialSetup { get; set; }
    public bool SetupCompleted { get; set; }
    public int? PendingChangeRequestId { get; set; }
    public string? PendingSummary { get; set; }

    [Display(Name = "نوع الملكية")]
    public CompanyOwnershipType OwnershipType { get; set; } = CompanyOwnershipType.Sole;

    [Display(Name = "عمولة التوزيع %")]
    [Range(0, 100)]
    public decimal DistributionFeePercent { get; set; }

    [Display(Name = "زكاة صافي أرباح ل.س")]
    public bool ZakatEnabledSyp { get; set; }

    [Display(Name = "زكاة صافي أرباح $")]
    public bool ZakatEnabledUsd { get; set; }

    [Display(Name = "أساس الزكاة")]
    public CompanyZakatBasis ZakatBasis { get; set; } = CompanyZakatBasis.PercentOfNetProfit;

    [Display(Name = "نسبة/مبلغ ل.س")]
    [Range(0, 999999999)]
    public decimal ZakatAmountOrRateSyp { get; set; }

    [Display(Name = "نسبة/مبلغ $")]
    [Range(0, 999999999)]
    public decimal ZakatAmountOrRateUsd { get; set; }

    [Display(Name = "تكرار الزكاة")]
    public CompanyZakatFrequency ZakatFrequency { get; set; } = CompanyZakatFrequency.Yearly;

    public bool ZakatEnabled => ZakatEnabledSyp || ZakatEnabledUsd;

    /// <summary>مديرو الشركة على نفس الشبكة — لاختيار الشريك من القائمة.</summary>
    public List<CompanyPartnerCandidateViewModel> EligibleAdmins { get; set; } = [];

    public List<CompanyPartnerInputModel> Partners { get; set; } = [];
}

public sealed class CompanySettingsChangeRequestListItem
{
    public int Id { get; set; }
    public string Summary { get; set; } = string.Empty;
    public string StatusLabel { get; set; } = string.Empty;
    public CompanySettingsChangeStatus Status { get; set; }
    public bool IsInitialSetup { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public string RequestedBy { get; set; } = string.Empty;
    public bool CanDecide { get; set; }
    public CompanySettingsApprovalDecision? MyDecision { get; set; }
    public List<string> ApprovalLines { get; set; } = [];
}

/// <summary>مركز إعدادات الشركة — بوابة منظمة لكل إعدادات الشركة دون تغيير الهوية البصرية للنظام.</summary>
public sealed class CompanySettingsHubViewModel
{
    public string CompanyName { get; set; } = string.Empty;
    public bool SetupCompleted { get; set; }
    public int PendingApprovalsCount { get; set; }
    public string OwnershipTypeLabel { get; set; } = string.Empty;
    public string? LogoPath { get; set; }
    public string? Governorates { get; set; }
    public string NetworkStatusLabel { get; set; } = string.Empty;
    public int VisibleSocialCount { get; set; }
    public int VisibleComplaintCount { get; set; }
    public bool SmartPayEnabled { get; set; }
    public bool HasDocumentLogo { get; set; }
    public bool HasDocumentStamp { get; set; }
    public string ActiveSection { get; set; } = "overview";
}

public sealed class CompanySettingsBasicsFormViewModel
{
    public int NetworkId { get; set; }
    public string CompanyName { get; set; } = string.Empty;

    [Display(Name = "اسم الشركة / الشبكة")]
    [Required(ErrorMessage = "اسم الشركة مطلوب")]
    [MaxLength(150)]
    public string Name { get; set; } = string.Empty;

    [Display(Name = "المحافظات / مناطق التغطية")]
    [MaxLength(2000)]
    public string? Governorates { get; set; }

    [Display(Name = "ملاحظات")]
    [MaxLength(2000)]
    public string? Notes { get; set; }

    [Display(Name = "حالة الشبكة")]
    public NetworkStatus Status { get; set; } = NetworkStatus.Active;

    public string? LogoPath { get; set; }

    [Display(Name = "شعار الشركة")]
    public IFormFile? LogoFile { get; set; }

    public bool IsMainCompanyNetwork { get; set; }

    [Display(Name = "سعر صرف الدولار (ل.س.ج)")]
    public decimal? DefaultUsdToSypExchangeRate { get; set; }

    [Display(Name = "خصم VIP الافتراضي %")]
    [Range(0, 100)]
    public decimal VipDiscountPercent { get; set; }

    [Display(Name = "مهلة السماح VIP (أيام)")]
    [Range(0, 365)]
    public int VipGraceDays { get; set; }

    [Display(Name = "عدم فصل المميزين تلقائياً")]
    public bool VipSkipAutoDisable { get; set; }
}

public sealed class CompanySettingsDocumentsFormViewModel
{
    public string CompanyName { get; set; } = string.Empty;
    public string? PreviewLogoPath { get; set; }
    public string? StampImagePath { get; set; }
    public string? SignatureImagePath { get; set; }

    [Display(Name = "إظهار الشعار في المستندات")]
    public bool ShowLogo { get; set; } = true;

    [Display(Name = "اللون الأساسي للمستندات")]
    [MaxLength(20)]
    public string PrimaryColor { get; set; } = "#1B3A4B";

    [Display(Name = "نص تذييل المستندات")]
    [MaxLength(500)]
    public string? FooterText { get; set; }

    [Display(Name = "إظهار تاريخ الإنشاء")]
    public bool ShowGeneratedAt { get; set; } = true;

    [Display(Name = "صورة الختم")]
    public IFormFile? StampFile { get; set; }

    [Display(Name = "صورة التوقيع")]
    public IFormFile? SignatureFile { get; set; }

    [Display(Name = "حذف الختم الحالي")]
    public bool RemoveStamp { get; set; }

    [Display(Name = "حذف التوقيع الحالي")]
    public bool RemoveSignature { get; set; }
}

public sealed class CompanySettingsOperationsFormViewModel
{
    public string CompanyName { get; set; } = string.Empty;

    [Display(Name = "شام كاش الذكي")]
    public bool SmartPayEnabled { get; set; }

    [Display(Name = "سياسة مسار الاشتراك")]
    public SmartPayAllocationPolicy SmartPayAllocationPolicy { get; set; } =
        SmartPayAllocationPolicy.AutoAllocate;

    [Display(Name = "صلاحية طلب الدفع (دقائق)")]
    [Range(5, 1440)]
    public int SmartIntentTtlMinutes { get; set; } = 60;

    [Display(Name = "تجديد المتأخر أكثر من شهر")]
    public OverdueRenewalPolicy OverdueRenewalPolicy { get; set; } =
        OverdueRenewalPolicy.PayArrears;

    [Display(Name = "توحيد يوم انتهاء الاشتراك")]
    public bool UnifiedSubscriptionEndDayEnabled { get; set; }

    [Display(Name = "يوم الانتهاء من كل شهر")]
    [Range(1, 31)]
    public int? UnifiedSubscriptionEndDay { get; set; }

    [Display(Name = "ساعة الانتهاء")]
    [Range(0, 23)]
    public int? UnifiedSubscriptionEndHour { get; set; } = 23;

    [Display(Name = "دقيقة الانتهاء")]
    [Range(0, 59)]
    public int? UnifiedSubscriptionEndMinute { get; set; } = 59;
}
