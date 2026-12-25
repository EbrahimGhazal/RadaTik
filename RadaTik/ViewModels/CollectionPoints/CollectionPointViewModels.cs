using RadaTik.Models;
using System.ComponentModel.DataAnnotations;

namespace RadaTik.ViewModels.CollectionPoints
{
    public class CreateCollectionPointViewModel
    {
        [Required(ErrorMessage = "اسم المستخدم مطلوب")]
        [Display(Name = "اسم المستخدم")]
        public string UserName { get; set; } = string.Empty;

        [Required(ErrorMessage = "البريد الإلكتروني مطلوب")]
        [EmailAddress(ErrorMessage = "البريد الإلكتروني غير صالح")]
        [Display(Name = "البريد الإلكتروني")]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "كلمة المرور مطلوبة")]
        [DataType(DataType.Password)]
        [StringLength(100, MinimumLength = 8, ErrorMessage = "كلمة المرور يجب أن تكون على الأقل 8 أحرف")]
        [Display(Name = "كلمة المرور")]
        public string Password { get; set; } = string.Empty;

        [DataType(DataType.Password)]
        [Display(Name = "تأكيد كلمة المرور")]
        [Compare("Password", ErrorMessage = "كلمة المرور وتأكيدها غير متطابقتان")]
        public string ConfirmPassword { get; set; } = string.Empty;

        [Required(ErrorMessage = "الاسم الثلاثي مطلوب")]
        [Display(Name = "الاسم الثلاثي")]
        public string FullName { get; set; } = string.Empty;

        [Display(Name = "رقم الجوال")]
        public string? PhoneNumber { get; set; }

        [Display(Name = "العنوان")]
        public string? Address { get; set; }

        [Display(Name = "خط العرض")]
        public double? Latitude { get; set; }

        [Display(Name = "خط الطول")]
        public double? Longitude { get; set; }

        [Display(Name = "الموقع على الخريطة")]
        public string? MapLocation { get; set; }

        [Display(Name = "الرصيد الابتدائي")]
        [DataType(DataType.Currency)]
        [Range(typeof(decimal), "0", "999999999999", ErrorMessage = "الرصيد الابتدائي يجب أن يكون صفراً أو قيمة موجبة")]
        public decimal InitialBalance { get; set; }
    }

    public class EditCollectionPointViewModel
    {
        public int Id { get; set; }

        public string UserId { get; set; } = string.Empty;

        [Display(Name = "اسم نقطة التحصيل")]
        public string UserName { get; set; } = string.Empty;

        [Display(Name = "الرصيد الحالي")]
        [DataType(DataType.Currency)]
        public decimal CurrentBalance { get; set; }

        [Display(Name = "الرصيد الجديد")]
        [DataType(DataType.Currency)]
        [Required(ErrorMessage = "الرجاء إدخال الرصيد الجديد")]
        [Range(typeof(decimal), "0", "999999999999", ErrorMessage = "الرصيد الجديد يجب أن يكون صفراً أو قيمة موجبة")]
        public decimal NewBalance { get; set; }
    }

    public class CollectionPointDetailsViewModel
    {
        public int AccountId { get; set; }
        public string UserId { get; set; } = string.Empty;
        public string UserName { get; set; } = string.Empty;
        public decimal CurrentBalance { get; set; }
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
        public DateTime PrintedAt { get; set; } = DateTime.Now;
        /// <summary>إجمالي المبلغ الصافي (بعد خصم عمولة التحصيل).</summary>
        public decimal TotalAmount { get; set; }
        /// <summary>إجمالي عمولة التحصيل المحفوظة/المرتبطة.</summary>
        public decimal TotalCommission { get; set; }
        /// <summary>إجمالي المبالغ المدفوعة (الكلي).</summary>
        public decimal GrandTotal { get; set; }
        // توافق خلفي مع قوالب/اختبارات قديمة كانت تستخدم تفكيك الضريبة.
        public decimal TotalWithoutTax { get => TotalAmount; set => TotalAmount = value; }
        public decimal TaxAmount { get => TotalCommission; set => TotalCommission = value; }
        public decimal TotalWithTax { get => GrandTotal; set => GrandTotal = value; }
        public int ResultCount { get; set; }
        public List<PaymentTransaction> Transactions { get; set; } = new();
        public List<CollectionPointDetailsPrintRow> PrintRows { get; set; } = new();

        public string PeriodLabel => CollectionPointPeriodLabel.Format(From, To);
    }

    public class CollectionPointDetailsPrintRow
    {
        public int Sequence { get; set; }
        public string FullName { get; set; } = "";
        public string PhoneNumber { get; set; } = "";
        public string ProfileSpeed { get; set; } = "";
        public string OperationTypeLabel { get; set; } = "";
        public decimal Amount { get; set; }
        public decimal Commission { get; set; }
        public decimal Total { get; set; }
        public decimal AmountPaid { get => Total; set => Total = value; }
        public DateTime PaymentDate { get; set; }
    }

    /// <summary>تقرير تسديدات مشتركي الشركة عبر نقاط التحصيل.</summary>
    public class CollectionPointPaymentsReportViewModel
    {
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
        public string? CollectionPointUserId { get; set; }
        public DateTime PrintedAt { get; set; } = DateTime.Now;
        public decimal TotalAmount { get; set; }
        public decimal TotalCommission { get; set; }
        public decimal GrandTotal { get; set; }
        public decimal TotalWithoutTax { get => TotalAmount; set => TotalAmount = value; }
        public decimal TaxAmount { get => TotalCommission; set => TotalCommission = value; }
        public decimal TotalWithTax { get => GrandTotal; set => GrandTotal = value; }
        public int ResultCount { get; set; }
        public List<CollectionPointPaymentReportRow> Rows { get; set; } = new();
        public List<CollectionPointFilterOption> CollectionPointOptions { get; set; } = new();

        public string PeriodLabel => CollectionPointPeriodLabel.Format(From, To);
    }

    public class CollectionPointPaymentReportRow
    {
        public int Sequence { get; set; }
        public DateTime PaymentDate { get; set; }
        public string SubscriberName { get; set; } = "";
        public string PhoneNumber { get; set; } = "";
        public string ProfileSpeed { get; set; } = "";
        public string CollectionPointName { get; set; } = "";
        public int? CollectionPointAccountId { get; set; }
        public string OperationTypeLabel { get; set; } = "";
        public string OperationType { get; set; } = "";
        public decimal Amount { get; set; }
        public decimal Commission { get; set; }
        public decimal Total { get; set; }
        public decimal AmountPaid { get => Total; set => Total = value; }
    }

    public class CollectionPointFilterOption
    {
        public string UserId { get; set; } = "";
        public string DisplayName { get; set; } = "";
    }

    internal static class CollectionPointPeriodLabel
    {
        public static string Format(DateTime? from, DateTime? to)
        {
            if (from.HasValue && to.HasValue)
            {
                return $"من {from:yyyy/MM/dd} إلى {to:yyyy/MM/dd}";
            }

            if (from.HasValue)
            {
                return $"من {from:yyyy/MM/dd}";
            }

            if (to.HasValue)
            {
                return $"حتى {to:yyyy/MM/dd}";
            }

            return "كل العمليات";
        }
    }
}

