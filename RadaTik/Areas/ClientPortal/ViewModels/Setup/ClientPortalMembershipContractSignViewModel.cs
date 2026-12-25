using System.ComponentModel.DataAnnotations;

namespace RadaTik.Areas.ClientPortal.ViewModels.Setup;

public sealed class ClientPortalMembershipContractSignViewModel
{
    public string ContractTitle { get; set; } = "عقد انضمام";
    public string RecordNumber { get; set; } = "-";
    public string LicenseNumber { get; set; } = "-";
    public string BodyHtml { get; set; } = string.Empty;
    public string NetworkName { get; set; } = string.Empty;
    public string SubscriberName { get; set; } = string.Empty;
    public string SubscriberNumber { get; set; } = string.Empty;
    public DateTime ContractDate { get; set; } = DateTime.Today;

    [Required(ErrorMessage = "اكتب الاسم الكامل")]
    [StringLength(200, MinimumLength = 2, ErrorMessage = "الاسم غير صالح")]
    [Display(Name = "الاسم الكامل للتوقيع")]
    public string SignerFullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "التوقيع مطلوب")]
    [Display(Name = "التوقيع الإلكتروني")]
    public string SignatureDataUrl { get; set; } = string.Empty;

    [Range(typeof(bool), "true", "true", ErrorMessage = "يجب الموافقة على بنود العقد")]
    [Display(Name = "أوافق على بنود العقد")]
    public bool AgreeToTerms { get; set; }
}
