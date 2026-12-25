using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Http;
using RadaTik.Models;
using RadaTik.Security;
using System.ComponentModel.DataAnnotations;

namespace RadaTik.ViewModels.Account
{
    public class LoginViewModel
    {
        [Required(ErrorMessage = "اسم المستخدم أو رقم الجوال مطلوب")]
        [Display(Name = "اسم المستخدم أو رقم الجوال")]
        public string UserName { get; set; } = string.Empty;

        [Required(ErrorMessage = "كلمة المرور مطلوبة")]
        [DataType(DataType.Password)]
        [Display(Name = "كلمة المرور")]
        public string Password { get; set; } = string.Empty;

        [Display(Name = "تذكرني")]
        public bool RememberMe { get; set; }

        public string? AppRole { get; set; }
    }

    public class RegisterViewModel
    {
        [Required(ErrorMessage = "اسم المستخدم مطلوب")]
        [Display(Name = "اسم المستخدم")]
        [RegularExpression(
            UserNameRules.AllowedPattern,
            ErrorMessage = UserNameRules.InvalidMessage)]
        public string UserName { get; set; } = string.Empty;

        [Required(ErrorMessage = "البريد الإلكتروني مطلوب")]
        [EmailAddress(ErrorMessage = "البريد الإلكتروني غير صحيح")]
        [Display(Name = "البريد الإلكتروني")]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "كلمة المرور مطلوبة")]
        [StringLength(100, ErrorMessage = "كلمة المرور يجب أن تكون على الأقل {2} حرف", MinimumLength = 8)]
        [DataType(DataType.Password)]
        [Display(Name = "كلمة المرور")]
        public string Password { get; set; } = string.Empty;

        [DataType(DataType.Password)]
        [Display(Name = "تأكيد كلمة المرور")]
        [Compare("Password", ErrorMessage = "كلمة المرور وتأكيد كلمة المرور غير متطابقتين")]
        public string ConfirmPassword { get; set; } = string.Empty;

        [Display(Name = "الاسم الكامل")]
        public string? FullName { get; set; }

        [Display(Name = "رقم الهاتف")]
        public string? PhoneNumber { get; set; }

        [Display(Name = "الأدوار")]
        public List<string>? Roles { get; set; }

        public List<SelectListItem>? AllRoles { get; set; }
    }

    public class ProfileViewModel
    {
        public string Id { get; set; } = string.Empty;
        public string? UserName { get; set; }
        [Display(Name = "البريد الإلكتروني")]
        [EmailAddress(ErrorMessage = "البريد الإلكتروني غير صالح")]
        [StringLength(256)]
        public string? Email { get; set; }
        [Display(Name = "الاسم الكامل")]
        [StringLength(100, ErrorMessage = "الاسم الكامل طويل جداً")]
        public string? FullName { get; set; }
        [Display(Name = "رقم الجوال")]
        [StringLength(20, ErrorMessage = "رقم الجوال طويل جداً")]
        public string? PhoneNumber { get; set; }
        [Display(Name = "العنوان")]
        [StringLength(500, ErrorMessage = "العنوان طويل جداً")]
        public string? Address { get; set; }
        [Display(Name = "خط العرض")]
        public double? AddressLatitude { get; set; }
        [Display(Name = "خط الطول")]
        public double? AddressLongitude { get; set; }
        public List<string> Roles { get; set; } = new();
        public string? ShamCashQrCodePath { get; set; }
        [Display(Name = "صورة QR شام كاش")]
        public IFormFile? ShamCashQrCodeFile { get; set; }
        [Display(Name = "حذف QR الحالي")]
        public bool RemoveShamCashQrCode { get; set; }
    }

    public class ChangePasswordViewModel
    {
        [Required(ErrorMessage = "كلمة المرور الحالية مطلوبة")]
        [DataType(DataType.Password)]
        [Display(Name = "كلمة المرور الحالية")]
        public string CurrentPassword { get; set; } = string.Empty;

        [Required(ErrorMessage = "كلمة المرور الجديدة مطلوبة")]
        [DataType(DataType.Password)]
        [Display(Name = "كلمة المرور الجديدة")]
        [MinLength(8, ErrorMessage = "كلمة المرور يجب ألا تقل عن 8 أحرف")]
        public string NewPassword { get; set; } = string.Empty;

        [Required(ErrorMessage = "تأكيد كلمة المرور مطلوب")]
        [DataType(DataType.Password)]
        [Display(Name = "تأكيد كلمة المرور الجديدة")]
        [Compare(nameof(NewPassword), ErrorMessage = "كلمة المرور وتأكيدها غير متطابقين")]
        public string ConfirmNewPassword { get; set; } = string.Empty;
    }

    public class ForgotPasswordViewModel
    {
        [Required(ErrorMessage = "أدخل اسم المستخدم أو البريد أو رقم الجوال")]
        [StringLength(100, MinimumLength = 3, ErrorMessage = "يجب إدخال 3 أحرف على الأقل")]
        [Display(Name = "اسم المستخدم أو البريد أو الجوال")]
        public string AccountLookup { get; set; } = string.Empty;

        /// <summary>توافق مؤقت مع مسارات الاستعادة القديمة التي ما زالت تستخدم Email.</summary>
        public string Email
        {
            get => AccountLookup;
            set => AccountLookup = value;
        }

        /// <summary>
        /// مسار الاستعادة اليدوي فقط حالياً (البريد مخفي). التوجيه لمدير الشركة/النظام تلقائي حسب الدور.
        /// </summary>
        [Display(Name = "طريقة الاستعادة")]
        public PasswordResetMethod ResetMethod { get; set; } = PasswordResetMethod.AdminRequest;

        [Display(Name = "ملاحظات")]
        [StringLength(500)]
        public string? Notes { get; set; }
    }

    public class VerifyCodeViewModel
    {
        [Required(ErrorMessage = "رمز التحقق مطلوب")]
        [StringLength(6, MinimumLength = 6, ErrorMessage = "رمز التحقق يجب أن يكون 6 أرقام")]
        [Display(Name = "رمز التحقق")]
        public string Code { get; set; } = string.Empty;
    }

    public class ResetPasswordViewModel
    {
        [Required(ErrorMessage = "كلمة المرور الجديدة مطلوبة")]
        [StringLength(100, ErrorMessage = "كلمة المرور مطلوبة", MinimumLength = 1)]
        [DataType(DataType.Password)]
        [Display(Name = "كلمة المرور الجديدة")]
        public string NewPassword { get; set; } = string.Empty;

        [DataType(DataType.Password)]
        [Display(Name = "تأكيد كلمة المرور")]
        [Compare("NewPassword", ErrorMessage = "كلمة المرور وتأكيدها غير متطابقتين")]
        public string ConfirmPassword { get; set; } = string.Empty;
    }
}

