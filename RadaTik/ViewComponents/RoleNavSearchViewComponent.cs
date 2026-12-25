using Microsoft.AspNetCore.Mvc;
using RadaTik.Navigation;
using RadaTik.Security;

namespace RadaTik.ViewComponents;

/// <summary>
/// بحث تنقّل داخل دور المستخدم. يعتمد على نفس كتالوج السايدبار المصفّى بالصلاحيات.
/// جاهز للتوسعة: مدير الشركة، الموظف، مدير النظام، العميل، نقطة التحصيل.
/// </summary>
public sealed class RoleNavSearchViewComponent : ViewComponent
{
    private readonly ICompanySidebarNavBuilder _builder;

    public RoleNavSearchViewComponent(ICompanySidebarNavBuilder builder)
    {
        _builder = builder;
    }

    public async Task<IViewComponentResult> InvokeAsync()
    {
        CompanySidebarRole role = ResolveRole();
        SidebarNavViewModel sidebar = await _builder.BuildAsync(
            HttpContext.User,
            HttpContext,
            role,
            HttpContext.RequestAborted);

        RoleNavSearchViewModel vm = RoleNavSearchBuilder.Build(sidebar);
        return View(vm);
    }

    private CompanySidebarRole ResolveRole()
    {
        if (ViewContext.ViewData["AppSidebarRole"] is CompanySidebarRole fromSidebar)
        {
            return fromSidebar;
        }

        string? area = ViewContext.RouteData.Values["area"]?.ToString();
        if (string.Equals(area, "SystemAdmin", StringComparison.OrdinalIgnoreCase))
        {
            return CompanySidebarRole.SystemAdmin;
        }

        if (string.Equals(area, "ClientPortal", StringComparison.OrdinalIgnoreCase))
        {
            return CompanySidebarRole.Client;
        }

        if (string.Equals(area, "CollectionPoint", StringComparison.OrdinalIgnoreCase))
        {
            return CompanySidebarRole.CollectionPoint;
        }

        if (string.Equals(area, "CompanyEmployee", StringComparison.OrdinalIgnoreCase))
        {
            return CompanySidebarRole.Employee;
        }

        var user = HttpContext.User;
        bool companyManager = user.IsInRole(RoleNames.NetworkAdministrator) ||
                              user.IsInRole(RoleNames.SystemAdministrator);
        bool employee = user.IsInRole(RoleNames.CompanyEmployee) ||
                        user.IsInRole(RoleNames.EmployeeLegacy);

        if (employee && !companyManager)
        {
            return CompanySidebarRole.Employee;
        }

        if (user.IsInRole(RoleNames.Client))
        {
            return CompanySidebarRole.Client;
        }

        if (user.IsInRole(RoleNames.CollectionPoint))
        {
            return CompanySidebarRole.CollectionPoint;
        }

        if (user.IsInRole(RoleNames.SystemAdministrator) &&
            string.Equals(area, "SystemAdmin", StringComparison.OrdinalIgnoreCase))
        {
            return CompanySidebarRole.SystemAdmin;
        }

        return CompanySidebarRole.Admin;
    }
}
