using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using RadaTik.Security;

namespace RadaTik.Filters;

/// <summary>
/// يحوّل طلبات عرض المشتركين على المسار الجذر إلى منطقة الدور، ويبقي طلبات الحفظ على المتحكم الأساسي.
/// </summary>
public sealed class RootClientsGetRedirectFilter : IAsyncActionFilter
{
    public Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        HttpRequest request = context.HttpContext.Request;
        if (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method))
        {
            return next();
        }

        RouteData route = context.RouteData;
        string? area = route.Values["area"]?.ToString();
        if (!string.IsNullOrWhiteSpace(area))
        {
            return next();
        }

        string? controller = route.Values["controller"]?.ToString();
        if (!string.Equals(controller, "Clients", StringComparison.OrdinalIgnoreCase))
        {
            return next();
        }

        System.Security.Claims.ClaimsPrincipal user = context.HttpContext.User;
        string action = route.Values["action"]?.ToString() ?? "Index";
        string? id = route.Values["id"]?.ToString();
        bool hasId = !string.IsNullOrWhiteSpace(id);

        if (user.IsInRole(RoleNames.NetworkAdministrator) || user.IsInRole(RoleNames.SystemAdministrator))
        {
            RouteValueDictionary values = new()
            {
                ["action"] = action
            };
            if (hasId)
            {
                values["id"] = id;
            }

            CopyQuery(request, values);
            context.Result = new RedirectToRouteResult("networkManager-clients", values);
            return Task.CompletedTask;
        }

        if (user.IsInRole(RoleNames.CompanyEmployee) || user.IsInRole(RoleNames.EmployeeLegacy))
        {
            RouteValueDictionary values = new()
            {
                ["area"] = "CompanyEmployee"
            };
            if (hasId)
            {
                values["id"] = id;
            }

            CopyQuery(request, values);
            context.Result = new RedirectToActionResult(action, "Clients", values);
            return Task.CompletedTask;
        }

        return next();
    }

    private static void CopyQuery(HttpRequest request, RouteValueDictionary values)
    {
        foreach (var pair in request.Query)
        {
            if (values.ContainsKey(pair.Key))
            {
                continue;
            }

            if (pair.Key.Equals("controller", StringComparison.OrdinalIgnoreCase)
                || pair.Key.Equals("action", StringComparison.OrdinalIgnoreCase)
                || pair.Key.Equals("area", StringComparison.OrdinalIgnoreCase)
                || pair.Key.Equals("id", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            values[pair.Key] = pair.Value.ToString();
        }
    }
}
