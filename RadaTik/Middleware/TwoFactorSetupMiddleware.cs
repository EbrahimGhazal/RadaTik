using Microsoft.AspNetCore.Identity;
using RadaTik.Models;
using RadaTik.Security;

namespace RadaTik.Middleware;

/// <summary>
/// Optionally forces roles listed in Security:TwoFactor:EnforceForRoles to finish authenticator setup.
/// Empty list = fully optional 2FA.
/// </summary>
public sealed class TwoFactorSetupMiddleware(RequestDelegate next, IConfiguration configuration)
{
    public async Task InvokeAsync(HttpContext context, UserManager<ApplicationUser> userManager)
    {
        if (context.User?.Identity?.IsAuthenticated != true)
        {
            await next(context);
            return;
        }

        string path = context.Request.Path.Value ?? string.Empty;
        if (IsExemptPath(path))
        {
            await next(context);
            return;
        }

        IReadOnlyList<string> enforcedRoles = TwoFactorPolicy.ResolveEnforcedRoles(configuration);
        if (enforcedRoles.Count == 0 || !enforcedRoles.Any(role => context.User.IsInRole(role)))
        {
            await next(context);
            return;
        }

        ApplicationUser? user = await userManager.GetUserAsync(context.User);
        if (user == null || user.TwoFactorEnabled)
        {
            await next(context);
            return;
        }

        if (path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.Response.ContentType = "application/json; charset=utf-8";
            await context.Response.WriteAsync(
                "{\"ok\":false,\"needsTwoFactorSetup\":true,\"message\":\"يجب تفعيل التحقق بخطوتين أولاً\",\"setupUrl\":\"/Account/enableAuthenticator\"}");
            return;
        }

        context.Response.Redirect("/Account/enableAuthenticator");
    }

    private static bool IsExemptPath(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return true;
        }

        return path.StartsWith("/Account/enableAuthenticator", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/Account/skipEnableAuthenticator", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/Account/disableTwoFactor", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/Account/loginWith2fa", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/Account/sendWhatsApp2faCode", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/Account/logout", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/Account/login", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/Account/accessDenied", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/api/security/csp-reports", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/css/", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/js/", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/lib/", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/images/", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/brand/", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/favicon", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/health", StringComparison.OrdinalIgnoreCase);
    }
}
