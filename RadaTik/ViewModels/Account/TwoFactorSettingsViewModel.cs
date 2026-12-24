namespace RadaTik.ViewModels.Account;

public sealed class TwoFactorSettingsViewModel
{
    public bool Enabled { get; set; }

    public bool CanChange { get; set; } = true;

    public string ReturnUrl { get; set; } = string.Empty;
}
