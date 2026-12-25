using System.Security.Claims;
using RadaTik.Security;

namespace RadaTik.Middleware;

/// <summary>
/// Applies deferred 2FA trusted-device cookie after redirect from LoginWith2fa,
/// then strips the one-time ticket from the URL.
/// </summary>
public sealed class TrustedDeviceCookieMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, TwoFactorDeviceRememberCookie trustedDevice)
    {
        if (HttpMethods.IsGet(context.Request.Method)
            && context.User?.Identity?.IsAuthenticated == true
            && context.Request.Query.ContainsKey(TwoFactorDeviceRememberCookie.PendingQueryKey))
        {
            string? userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!string.IsNullOrWhiteSpace(userId)
                && trustedDevice.TryConsumePendingAndSetCookie(context, userId, securityStamp: null))
            {
                string cleanUrl = TwoFactorDeviceRememberCookie.StripPendingQuery(context.Request);
                context.Response.Redirect(cleanUrl);
                return;
            }
        }

        await next(context);
    }
}
