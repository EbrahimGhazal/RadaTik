using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using RadaTik.Models;

namespace RadaTik.Security;

/// <summary>
/// Trusted-device remember never uses Identity TwoFactorRememberMeScheme
/// (that auth ticket caused Cloudflare 502 on mobile when Set-Cookie failed).
/// </summary>
public sealed class RadaTikSignInManager : SignInManager<ApplicationUser>
{
    private readonly TwoFactorDeviceRememberCookie _trustedDevice;

    public RadaTikSignInManager(
        UserManager<ApplicationUser> userManager,
        IHttpContextAccessor contextAccessor,
        IUserClaimsPrincipalFactory<ApplicationUser> claimsFactory,
        IOptions<IdentityOptions> optionsAccessor,
        ILogger<SignInManager<ApplicationUser>> logger,
        IAuthenticationSchemeProvider schemes,
        IUserConfirmation<ApplicationUser> confirmation,
        TwoFactorDeviceRememberCookie trustedDevice)
        : base(userManager, contextAccessor, claimsFactory, optionsAccessor, logger, schemes, confirmation)
    {
        _trustedDevice = trustedDevice;
    }

    /// <summary>Queues deferred cookie; does not write Set-Cookie on the current response.</summary>
    public string? QueueTrustedDeviceRemember(ApplicationUser user)
    {
        try
        {
            string ticket = _trustedDevice.QueuePending(user);
            return string.IsNullOrWhiteSpace(ticket) ? null : ticket;
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Failed to queue trusted 2FA device for {UserId}", user.Id);
            return null;
        }
    }

    public override Task RememberTwoFactorClientAsync(ApplicationUser user)
    {
        // Intentionally no-op for Identity scheme. Use QueueTrustedDeviceRemember + middleware.
        QueueTrustedDeviceRemember(user);
        return Task.CompletedTask;
    }

    public override Task<bool> IsTwoFactorClientRememberedAsync(ApplicationUser user)
    {
        if (Context != null && _trustedDevice.IsRemembered(Context, user))
        {
            return Task.FromResult(true);
        }

        // Do NOT call base — Identity TwoFactorRememberMeScheme reading/writing is unsafe behind Cloudflare.
        return Task.FromResult(false);
    }

    public override Task ForgetTwoFactorClientAsync()
    {
        if (Context != null)
        {
            try
            {
                _trustedDevice.Forget(Context);
            }
            catch (Exception ex)
            {
                Logger.LogDebug(ex, "Failed clearing trusted 2FA device cookie");
            }
        }

        return Task.CompletedTask;
    }
}
