using Microsoft.AspNetCore.Identity;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;

namespace RadaTik.Middleware;

/// <summary>
/// يمنع استمرار جلسة مدير شركة / موظف / مشترك عندما تكون شركتهم مجمّدة.
/// </summary>
public sealed class CompanyFreezeGuardMiddleware(
    RequestDelegate next,
    ILogger<CompanyFreezeGuardMiddleware> logger)
{
    public const string FrozenCompanyLoginQuery = "frozenCompany";
    public const string FrozenCompanyMessage =
        "تم تجميد الشركة من قبل إدارة النظام. لا يمكن استخدام الحساب حالياً. يرجى التواصل مع الدعم.";

    public async Task InvokeAsync(
        HttpContext context,
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        ApplicationDbContext db)
    {
        if (context.User?.Identity?.IsAuthenticated != true ||
            context.User.IsInRole(RoleNames.SystemAdministrator) ||
            context.User.IsInRole(RoleNames.CollectionPoint))
        {
            await next(context);
            return;
        }

        bool isCompanyScopedUser =
            context.User.IsInRole(RoleNames.Client) ||
            context.User.IsInRole(RoleNames.NetworkAdministrator) ||
            context.User.IsInRole(RoleNames.CompanyEmployee) ||
            context.User.IsInRole(RoleNames.EmployeeLegacy);

        if (!isCompanyScopedUser)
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
        if (user == null)
        {
            await next(context);
            return;
        }

        bool frozen;
        try
        {
            frozen = await NetworkHelper.IsUserCompanyFrozenAsync(db, user, CancellationToken.None);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            return;
        }

        if (!frozen)
        {
            await next(context);
            return;
        }

        logger.LogInformation(
            "Signing out frozen-company user {UserName} on path {Path}.",
            user.UserName,
            path);

        await signInManager.SignOutAsync();
        context.Session.Remove(AreaIsolationMiddleware.SessionKeyActiveArea);
        NetworkHelper.ClearCurrentNetworkId(context);
        context.Response.Redirect($"/Account/Login?{FrozenCompanyLoginQuery}=1");
    }

    private static bool IsAlwaysAllowed(string path) =>
        path.StartsWith("/Account/Login", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("/Account/Logout", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("/Account/forgotPassword", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("/health", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("/css/", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("/js/", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("/lib/", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("/images/", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("/favicon", StringComparison.OrdinalIgnoreCase);
}
