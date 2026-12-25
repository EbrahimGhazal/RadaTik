using System.ComponentModel.DataAnnotations;
using RadaTik.Models;
using RadaTik.Services;

namespace RadaTik.Areas.CompanyAdmin.ViewModels;

public sealed class LaunchCapitalFormViewModel
{
    [Display(Name = "مبلغ رأس المال")]
    [Range(0.01, 999999999999, ErrorMessage = "أدخل مبلغاً أكبر من صفر.")]
    public decimal Amount { get; set; }

    [Display(Name = "العملة")]
    public PricingCurrency Currency { get; set; } = PricingCurrency.SYP_New;

    /// <summary>1000 = الصندوق، 1300 = محفظة الشركة.</summary>
    [Display(Name = "مصدر التمويل")]
    [Required(ErrorMessage = "اختر مصدر التمويل.")]
    public string DebitAccountCode { get; set; } = CompanyAccountingService.CashAccountCode;

    public bool AlreadyPosted { get; set; }
    public string CompanyName { get; set; } = string.Empty;
}
