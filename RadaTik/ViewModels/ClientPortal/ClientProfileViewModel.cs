using System.ComponentModel.DataAnnotations;
using RadaTik.Models;

namespace RadaTik.ViewModels.ClientPortal
{
    /// <summary>بروفايل المشترك: بيانات قابلة للتعديل + عرض كامل لبيانات الاشتراك والحساب.</summary>
    public class ClientProfileViewModel
    {
        public int ClientId { get; set; }

        [Required(ErrorMessage = "الاسم الكامل مطلوب")]
        [Display(Name = "الاسم الكامل")]
        [StringLength(100, ErrorMessage = "الاسم يجب أن لا يتجاوز 100 حرف")]
        public string Name { get; set; } = "";

        [Display(Name = "البريد الإلكتروني")]
        [EmailAddress(ErrorMessage = "البريد الإلكتروني غير صالح")]
        [StringLength(256)]
        public string? Email { get; set; }

        [Required(ErrorMessage = "رقم الجوال مطلوب")]
        [Display(Name = "رقم الجوال")]
        [StringLength(15, ErrorMessage = "رقم الجوال يجب أن لا يتجاوز 15 رقماً")]
        [RegularExpression(@"^[\d\s\-\+]+$", ErrorMessage = "رقم الجوال يجب أن يحتوي على أرقام فقط")]
        public string PhoneNumber { get; set; } = "";

        [Display(Name = "الرقم الوطني")]
        public string? NationalId { get; set; }

        [Display(Name = "مكان السكن")]
        [StringLength(500, ErrorMessage = "مكان السكن يجب أن لا يتجاوز 500 حرف")]
        public string? ResidenceAddress { get; set; }

        [Display(Name = "العمل الوظيفي")]
        [StringLength(100)]
        public string? Occupation { get; set; }

        [Display(Name = "مكان العمل")]
        [StringLength(200)]
        public string? Workplace { get; set; }

        [Display(Name = "البناء")]
        [StringLength(150)]
        public string? Building { get; set; }

        [Display(Name = "الطابق")]
        [StringLength(50)]
        public string? Floor { get; set; }

        [Display(Name = "مصدر الكهرباء")]
        [StringLength(100)]
        public string? PowerSource { get; set; }

        [Display(Name = "خط العرض")]
        public double? Latitude { get; set; }

        [Display(Name = "خط الطول")]
        public double? Longitude { get; set; }

        [Display(Name = "اسم دخول النظام")]
        public string? SystemUserName { get; set; }

        [Display(Name = "اسم المستخدم على MikroTik")]
        public string? MikroTikUserName { get; set; }

        public bool IsVip { get; set; }
        public string? VipNote { get; set; }
        public DateTime? VipSince { get; set; }
        public ClientVipBenefitKind VipBenefitKind { get; set; }
        public decimal VipDiscountPercent { get; set; }

        public string? NationalIdFrontPath { get; set; }
        public string? NationalIdBackPath { get; set; }

        // ——— عرض فقط: الاشتراك والحساب ———
        [Display(Name = "الباقة / البروفايل")]
        public string? ProfileName { get; set; }

        [Display(Name = "حالة الحساب")]
        public bool IsActive { get; set; }

        [Display(Name = "الرصيد")]
        public decimal Balance { get; set; }

        public PricingCurrency AccountCurrency { get; set; }

        [Display(Name = "تاريخ بداية الخدمة")]
        public DateTime? ServiceStartDate { get; set; }

        [Display(Name = "تاريخ نهاية الخدمة")]
        public DateTime? ServiceEndDate { get; set; }

        [Display(Name = "تاريخ الفاتورة القادمة")]
        public DateTime? NextBillingDate { get; set; }

        [Display(Name = "تاريخ انتهاء الصلاحية")]
        public DateTime? AccountExpirationDate { get; set; }

        [Display(Name = "آخر تجديد")]
        public DateTime? LastRenewalDate { get; set; }

        [Display(Name = "تاريخ الإضافة")]
        public DateTime CreatedDate { get; set; }

        [Display(Name = "آخر تحديث")]
        public DateTime LastUpdated { get; set; }

        [Display(Name = "آخر ظهور متصل")]
        public DateTime? LastSeenOnlineUtc { get; set; }

        [Display(Name = "خادم MikroTik")]
        public string? ServerName { get; set; }

        [Display(Name = "عنوان الخادم")]
        public string? ServerHost { get; set; }

        [Display(Name = "الشبكة / الشركة")]
        public string? NetworkName { get; set; }

        [Display(Name = "المستقبل / القطاع")]
        public string? ReceiverName { get; set; }

        [Display(Name = "القطاع")]
        public string? SectorName { get; set; }

        [Display(Name = "الخدمة")]
        public string? Service { get; set; }

        [Display(Name = "عنوان IP")]
        public string? IpAddress { get; set; }

        [Display(Name = "عنوان MAC")]
        public string? MacAddress { get; set; }

        [Display(Name = "حالة الاتصال")]
        public string? ConnectionStatus { get; set; }

        [Display(Name = "وقت التشغيل")]
        public string? Uptime { get; set; }

        public string BalanceDisplay =>
            RadaTik.Helpers.CurrencyHelper.FormatAmount(Balance, AccountCurrency);

        public string AccountStatusLabel => IsActive ? "مفعّل" : "موقوف";

        public string VipBenefitLabel => VipBenefitKind switch
        {
            ClientVipBenefitKind.Discount => VipDiscountPercent > 0
                ? $"حسم {VipDiscountPercent:0.##}%"
                : "حسم VIP",
            ClientVipBenefitKind.PermanentlyFree => "مجاني دائماً",
            _ => "—"
        };
    }
}
