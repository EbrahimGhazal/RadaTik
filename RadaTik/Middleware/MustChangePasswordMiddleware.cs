using Microsoft.AspNetCore.Identity;
using RadaTik.Models;
using RadaTik.Security;

namespace RadaTik.Middleware;

/// <summary>
/// يفرض تغيير كلمة المرور على الأدوار التي لا تغطيها وسطاء التهيئة الحالية.
/// </summary>
public sealed class MustChangePasswordMiddleware(RequestDelegate next, ILogger<MustChangePasswordMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context, UserManager<ApplicationUser> userManager)
    {
        if (context.User?.Identity?.IsAuthenticated != true)
        {
            await next(context);
            return;
        }

        if (context.User.IsInRole(RoleNames.SystemAdministrator) ||
            context.User.IsInRole(RoleNames.NetworkAdministrator) ||
            context.User.IsInRole(RoleNames.Client))
        {
            await next(context);
            return;
        }

        string path = context.Request.Path.Value ?? string.Empty;
        if (IsAlwaysAllowed(path))
        {
            await next(context);
            return;
        }

        ApplicationUser? user = await userManager.GetUserAsync(context.User);
        if (user?.MustChangePassword != true)
        {
            await next(context);
            return;
        }

        string redirect = ResolvePasswordChangePath(context);
        if (path.StartsWith(redirect, StringComparison.OrdinalIgnoreCase) ||
            IsPasswordChangePath(path))
        {
            await next(context);
            return;
        }

        logger.LogInformation(
            "Redirecting {UserName} to required password change (blocked path: {Path}).",
            user.UserName,
            path);
        context.Response.Redirect(redirect);
    }

    private static bool IsAlwaysAllowed(string path) =>
        path.StartsWith("/Account/login", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("/Account/logout", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("/health", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("/css", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("/js", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("/lib", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("/uploads", StringComparison.OrdinalIgnoreCase);

    private static bool IsPasswordChangePath(string path) =>
        path.Contains("/ChangePassword", StringComparison.OrdinalIgnoreCase) ||
        path.Contains("/profile", StringComparison.OrdinalIgnoreCase) ||
        path.Contains("/Profile", StringComparison.OrdinalIgnoreCase) ||
        path.Contains("/setup/requiredPassword", StringComparison.OrdinalIgnoreCase);

    private static string ResolvePasswordChangePath(HttpContext context)
    {
        if (context.User.IsInRole(RoleNames.CompanyEmployee) ||
            context.User.IsInRole(RoleNames.EmployeeLegacy))
        {
            return "/employee/profile";
        }

        if (context.User.IsInRole(RoleNames.CollectionPoint))
        {
            return "/collectionPoint/profile";
        }

        if (context.User.IsInRole(RoleNames.SystemEmployee))
        {
            return "/systemAdmin/setup/requiredPassword";
        }

        if (context.User.IsInRole(RoleNames.RegulatoryViewer))
        {
            return "/regulatory";
        }

        return "/Account/Profile";
    }
}
