using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using RadaTik.Security;

namespace RadaTik.Middleware;

/// <summary>
/// Prevent switching between Areas while authenticated, unless the user logs out and logs in again.
/// We lock an "ActiveArea" in Session on first area request (or during login), then block other areas.
/// مدير النظام ومدير الشركة يمكنهم الوصول لأي منطقة (لإدارة نقاط التحصيل والعملاء وغيرها).
/// </summary>
public sealed class AreaIsolationMiddleware(RequestDelegate _next, ILogger<AreaIsolationMiddleware> _logger)
{
    public const string SessionKeyActiveArea = "ActiveArea";

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.User?.Identity?.IsAuthenticated != true)
        {
            await _next(context);
            return;
        }

        // Always allow auth endpoints.
        var path = context.Request.Path.Value ?? "";
        if (path.StartsWith("/Account/", StringComparison.OrdinalIgnoreCase))
        {
            await _next(context);
            return;
        }

        // مدير النظام وموظف النظام ومدير الشركة يمكنهم الوصول لأي منطقة
        if (context.User.IsInRole(RoleNames.SystemAdministrator)
            || context.User.IsInRole(RoleNames.SystemEmployee)
            || context.User.IsInRole(RoleNames.NetworkAdministrator))
        {
            await _next(context);
            return;
        }

        // موظف الشركة: وحّد المسارات القديمة /CompanyEmployee/* إلى /employee/*
        var isCompanyEmployeeUser =
            context.User.IsInRole(RoleNames.CompanyEmployee) || context.User.IsInRole(RoleNames.EmployeeLegacy);
        if (isCompanyEmployeeUser &&
            path.StartsWith("/CompanyEmployee", StringComparison.OrdinalIgnoreCase) &&
            TryMapCompanyAdminPathToEmployee(path, context.Request.QueryString.Value, out var legacyEmployeePath))
        {
            context.Session.SetString(SessionKeyActiveArea, "CompanyEmployee");
            RedirectToEmployeePath(context, legacyEmployeePath);
            return;
        }

        // موظف فقط: اربط الجلسة دائماً بواجهة الموظف.
        // إن فُتح رابط /networkManager أولاً كانت الجلسة تُقفل على CompanyAdmin ثم تُرفض /employee بـ 403.
        if (isCompanyEmployeeUser)
        {
            context.Session.SetString(SessionKeyActiveArea, "CompanyEmployee");

            var employeeRequestedArea = GetRequestedArea(context);
            if (string.Equals(employeeRequestedArea, "CompanyAdmin", StringComparison.OrdinalIgnoreCase) &&
                TryMapCompanyAdminPathToEmployee(path, context.Request.QueryString.Value, out var remappedEmployeePath))
            {
                _logger.LogInformation(
                    "Area switch remapped for employee user {UserName}: {FromPath} -> {ToPath}",
                    context.User.Identity?.Name ?? "unknown",
                    path + (context.Request.QueryString.Value ?? string.Empty),
                    remappedEmployeePath);
                RedirectToEmployeePath(context, remappedEmployeePath);
                return;
            }

            if (string.Equals(employeeRequestedArea, "CompanyAdmin", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogWarning(
                    "CompanyAdmin path blocked for employee user {UserName}: {RequestedPath}",
                    context.User.Identity?.Name ?? "unknown",
                    path + (context.Request.QueryString.Value ?? string.Empty));
                context.Response.Redirect("/employee/dashboard");
                return;
            }

            await _next(context);
            return;
        }

        var requestedArea = GetRequestedArea(context);
        if (string.IsNullOrWhiteSpace(requestedArea))
        {
            await _next(context);
            return;
        }

        var activeArea = context.Session.GetString(SessionKeyActiveArea);
        if (string.IsNullOrWhiteSpace(activeArea))
        {
            context.Session.SetString(SessionKeyActiveArea, requestedArea);
            await _next(context);
            return;
        }

        if (!string.Equals(activeArea, requestedArea, StringComparison.OrdinalIgnoreCase))
        {
            // Block switching areas without re-login.
            var redirectUrl =
                $"/Account/accessDenied?reason=areaSwitch&activeArea={Uri.EscapeDataString(activeArea)}&requestedArea={Uri.EscapeDataString(requestedArea)}";

            context.Response.Redirect(redirectUrl);
            return;
        }

        await _next(context);
    }

    private static string? GetRequestedArea(HttpContext context)
    {
        // Prefer routing "area" value when present.
        var routeData = context.GetRouteData();
        if (routeData?.Values != null && routeData.Values.TryGetValue("area", out var areaObj))
        {
            var area = areaObj?.ToString();
            if (!string.IsNullOrWhiteSpace(area))
            {
                return area;
            }
        }

        // Fall back to clean URL prefixes that represent an Area in this app.
        var p = context.Request.Path.Value ?? "";
        if (p.StartsWith("/networkManager", StringComparison.OrdinalIgnoreCase)) return "CompanyAdmin";
        if (p.StartsWith("/systemAdmin", StringComparison.OrdinalIgnoreCase)) return "SystemAdmin";
        // /employee و /CompanyEmployee (مسارات قديمة) كلاهما بوابة الموظف
        if (p.StartsWith("/employee", StringComparison.OrdinalIgnoreCase)
            || p.StartsWith("/CompanyEmployee", StringComparison.OrdinalIgnoreCase))
        {
            return "CompanyEmployee";
        }
        if (p.StartsWith("/clientPortal", StringComparison.OrdinalIgnoreCase)) return "ClientPortal";
        if (p.StartsWith("/collectionPoint", StringComparison.OrdinalIgnoreCase)) return "CollectionPoint";
        if (p.StartsWith("/regulatory", StringComparison.OrdinalIgnoreCase)) return "RegulatoryPortal";

        return null;
    }

    /// <summary>
    /// GET stays 302. POST/PUT keep method and body (307) so wizard forms are not dropped to Start.
    /// </summary>
    private static void RedirectToEmployeePath(HttpContext context, string location)
    {
        if (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
        {
            context.Response.Redirect(location);
            return;
        }

        context.Response.StatusCode = StatusCodes.Status307TemporaryRedirect;
        context.Response.Headers.Location = location;
    }

    private static bool TryMapCompanyAdminPathToEmployee(string path, string? queryString, out string mappedPath)
    {
        mappedPath = string.Empty;

        // توحيد المسارات القديمة /CompanyEmployee/... إلى /employee/...
        if (path.StartsWith("/CompanyEmployee", StringComparison.OrdinalIgnoreCase))
        {
            var legacyRelative = path["/CompanyEmployee".Length..];
            if (string.IsNullOrWhiteSpace(legacyRelative))
            {
                mappedPath = "/employee/dashboard" + (queryString ?? string.Empty);
            }
            else
            {
                mappedPath = "/employee" + legacyRelative + (queryString ?? string.Empty);
            }

            return true;
        }

        if (!path.StartsWith("/networkManager", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var relative = path["/networkManager".Length..];
        if (string.IsNullOrWhiteSpace(relative))
        {
            mappedPath = "/employee/dashboard" + (queryString ?? string.Empty);
            return true;
        }

        // نعيد التوجيه فقط للمسارات التي لها مقابل واضح في بوابة الموظف.
        var allowedEmployeeSegments = new[]
        {
            "/dashboard",
            "/Account",
            "/Sector",
            "/Receiver",
            "/Calibration",
            "/AntennaCalibration",
            "/RequestsManagement",
            "/Clients",
            "/Network"
        };

        var isAllowed = allowedEmployeeSegments.Any(seg =>
            relative.StartsWith(seg, StringComparison.OrdinalIgnoreCase));
        if (!isAllowed)
        {
            return false;
        }

        mappedPath = "/employee" + relative + (queryString ?? string.Empty);
        return true;
    }
}
