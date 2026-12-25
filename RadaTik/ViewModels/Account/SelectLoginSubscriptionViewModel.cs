using System.ComponentModel.DataAnnotations;
using RadaTik.Services.Auth;

namespace RadaTik.ViewModels.Account;

public sealed class SelectLoginSubscriptionViewModel
{
    [Required]
    public string UserName { get; set; } = string.Empty;

    [Required]
    [DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;

    public bool RememberMe { get; set; }

    public string? ReturnUrl { get; set; }

    public string? AppRole { get; set; }

    [Required(ErrorMessage = "اختر الاشتراك")]
    public int SelectedClientId { get; set; }

    public List<LoginSubscriptionCandidate> Candidates { get; set; } = [];
}
