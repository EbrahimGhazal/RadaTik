using Microsoft.AspNetCore.Mvc.Razor;

namespace RadaTik.Navigation;

/// <summary>
/// شاشات الموظف المشتركة تستخدم عروض المدير عندما لا توجد نسخة خاصة بالموظف.
/// التخطيط يبقى تخطيط الموظف عبر _ViewStart الخاص بمجلد العرض.
/// </summary>
public sealed class CompanyEmployeeMikroTikViewLocationExpander : IViewLocationExpander
{
    private static readonly HashSet<string> SharedControllers = new(StringComparer.OrdinalIgnoreCase)
    {
        "MikroTikServers",
        "Clients",
        "RequestsManagement",
        "Receiver",
        "Sector"
    };

    public void PopulateValues(ViewLocationExpanderContext context)
    {
    }

    public IEnumerable<string> ExpandViewLocations(
        ViewLocationExpanderContext context,
        IEnumerable<string> viewLocations)
    {
        if (!string.Equals(context.AreaName, "CompanyEmployee", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(context.ControllerName)
            || !SharedControllers.Contains(context.ControllerName))
        {
            return viewLocations;
        }

        return viewLocations.Concat(
        [
            "/Areas/CompanyAdmin/Views/{1}/{0}.cshtml",
            "/Areas/CompanyAdmin/Views/Shared/{0}.cshtml"
        ]);
    }
}
