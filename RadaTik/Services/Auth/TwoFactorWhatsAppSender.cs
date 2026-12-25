using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;

namespace RadaTik.Services.Auth;

/// <summary>
/// Sends login 2FA codes over WhatsApp using Security:TwoFactor:WhatsApp
/// or the company's verified renewal-reminder WhatsApp webhook.
/// </summary>
public sealed class TwoFactorWhatsAppSender(
    UserManager<ApplicationUser> userManager,
    ApplicationDbContext db,
    IConfiguration configuration,
    RenewalReminderOutboundService outbound,
    ILogger<TwoFactorWhatsAppSender> logger)
{
    private static readonly Regex Digits = new(@"\D+", RegexOptions.Compiled);

    public bool IsConfiguredForUser(ApplicationUser user)
    {
        string phone = DigitsOnly(user.PhoneNumber);
        if (phone.Length < 8)
        {
            return false;
        }

        return ResolveChannel(user) != null;
    }

    public string? MaskedPhone(ApplicationUser user)
    {
        string phone = DigitsOnly(user.PhoneNumber);
        if (phone.Length < 8)
        {
            return null;
        }

        if (phone.Length <= 4)
        {
            return "****";
        }

        return new string('*', Math.Max(0, phone.Length - 4)) + phone[^4..];
    }

    public async Task<(bool Ok, string Message)> SendLoginCodeAsync(
        ApplicationUser user,
        CancellationToken cancellationToken = default)
    {
        string phone = DigitsOnly(user.PhoneNumber);
        if (phone.Length < 8)
        {
            return (false, "لا يوجد رقم هاتف صالح على الحساب لإرسال واتساب.");
        }

        WhatsAppChannel? channel = ResolveChannel(user);
        if (channel == null)
        {
            return (false, "إرسال واتساب غير مُعدّ بعد. استخدم تطبيق المصادقة أو اضبط بوابة واتساب.");
        }

        string code = await userManager.GenerateTwoFactorTokenAsync(
            user,
            TokenOptions.DefaultPhoneProvider);

        string message =
            $"رمز التحقق لدخول RadaTik: {code}\nصالح لدقائق قليلة فقط. لا تشاركه مع أحد.";

        (bool ok, string? error) = await outbound.SendWhatsAppViaWebhookAsync(
            channel.ApiUrl,
            channel.AuthorizationHeader,
            phone,
            message,
            channel.BodyTemplate,
            channel.FromNumber,
            cancellationToken);

        if (!ok)
        {
            logger.LogWarning(
                "WhatsApp 2FA send failed for {UserName}: {Error}",
                user.UserName,
                error);
            return (false, error ?? "تعذر إرسال الرمز عبر واتساب.");
        }

        logger.LogInformation("WhatsApp 2FA code sent for {UserName}", user.UserName);
        string? masked = MaskedPhone(user);
        return (true, masked == null
            ? "تم إرسال رمز التحقق عبر واتساب."
            : $"تم إرسال رمز التحقق عبر واتساب إلى {masked}.");
    }

    private WhatsAppChannel? ResolveChannel(ApplicationUser user)
    {
        IConfigurationSection cfg = configuration.GetSection("Security:TwoFactor:WhatsApp");
        bool enabled = cfg.GetValue("Enabled", true);
        string? apiUrl = NullIfWhite(cfg["ApiUrl"]);
        if (enabled && apiUrl != null)
        {
            return new WhatsAppChannel(
                apiUrl,
                NullIfWhite(cfg["AuthorizationHeader"]),
                NullIfWhite(cfg["BodyTemplate"]),
                DigitsOnlyOrNull(cfg["FromNumber"]));
        }

        if (!user.NetworkId.HasValue)
        {
            return null;
        }

        // Sync lookup is fine for a small settings row during login 2FA.
        NetworkClientRenewalReminderSettings? row = db.Set<NetworkClientRenewalReminderSettings>()
            .AsNoTracking()
            .Where(x => x.NetworkId == user.NetworkId.Value)
            .OrderByDescending(x => x.WhatsAppVerifiedAt)
            .FirstOrDefault();

        if (row == null
            || !row.SendWhatsApp
            || string.IsNullOrWhiteSpace(row.WhatsAppApiUrl)
            || !row.WhatsAppVerifiedAt.HasValue)
        {
            return null;
        }

        return new WhatsAppChannel(
            row.WhatsAppApiUrl.Trim(),
            NullIfWhite(row.WhatsAppApiAuthorizationHeader),
            NullIfWhite(row.WhatsAppApiBodyTemplate),
            DigitsOnlyOrNull(row.WhatsAppDisplayNumber));
    }

    private static string DigitsOnly(string? value)
        => string.IsNullOrWhiteSpace(value) ? string.Empty : Digits.Replace(value, string.Empty);

    private static string? DigitsOnlyOrNull(string? value)
    {
        string digits = DigitsOnly(value);
        return digits.Length == 0 ? null : digits;
    }

    private static string? NullIfWhite(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private sealed record WhatsAppChannel(
        string ApiUrl,
        string? AuthorizationHeader,
        string? BodyTemplate,
        string? FromNumber);
}
