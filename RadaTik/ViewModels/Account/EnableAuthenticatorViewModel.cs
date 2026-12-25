using System.ComponentModel.DataAnnotations;

namespace RadaTik.ViewModels.Account;

public sealed class EnableAuthenticatorViewModel
{
    [Required(ErrorMessage = "أدخل الرمز من تطبيق المصادقة")]
    [StringLength(8, MinimumLength = 6, ErrorMessage = "رمز التحقق غير صالح")]
    [Display(Name = "رمز التحقق")]
    public string Code { get; set; } = string.Empty;

    public string? SharedKey { get; set; }

    public string? AuthenticatorUri { get; set; }

    public string? QrCodeImageBase64 { get; set; }

    /// <summary>When true, user may skip enabling 2FA.</summary>
    public bool IsOptional { get; set; } = true;

    public bool IsEnabled { get; set; }

    public bool CanDisable { get; set; } = true;

    public string? ReturnUrl { get; set; }
}
