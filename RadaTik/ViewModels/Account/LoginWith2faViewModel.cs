using System.ComponentModel.DataAnnotations;

namespace RadaTik.ViewModels.Account;

public sealed class LoginWith2faViewModel
{
    [Required(ErrorMessage = "أدخل رمز التحقق")]
    [StringLength(8, MinimumLength = 6, ErrorMessage = "رمز التحقق غير صالح")]
    [Display(Name = "رمز التحقق")]
    public string TwoFactorCode { get; set; } = string.Empty;

    public bool RememberMe { get; set; }

    public bool RememberMachine { get; set; } = true;

    public string? ReturnUrl { get; set; }

    public string? AppRole { get; set; }

    public bool CanSendWhatsApp { get; set; }

    public string? WhatsAppMaskedPhone { get; set; }

    public bool WhatsAppCodeSent { get; set; }
}
