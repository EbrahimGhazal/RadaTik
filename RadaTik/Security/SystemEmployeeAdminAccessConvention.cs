using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.ApplicationModels;

namespace RadaTik.Security;

/// <summary>
/// يوسّع دخول مدير النظام في منطقة SystemAdmin ليشمل موظف النظام (NOC).
/// </summary>
public sealed class SystemEmployeeAdminAccessConvention : IApplicationModelConvention
{
    public void Apply(ApplicationModel application)
    {
        foreach (ControllerModel controller in application.Controllers)
        {
            string? ns = controller.ControllerType.Namespace;
            if (ns == null || !ns.Contains(".Areas.SystemAdmin", StringComparison.Ordinal))
            {
                continue;
            }

            Widen(controller.Attributes);
            foreach (ActionModel action in controller.Actions)
            {
                Widen(action.Attributes);
            }
        }
    }

    private static void Widen(IReadOnlyList<object> attributes)
    {
        foreach (object attribute in attributes)
        {
            if (attribute is not AuthorizeAttribute auth || string.IsNullOrWhiteSpace(auth.Roles))
            {
                continue;
            }

            if (!auth.Roles.Contains(RoleNames.SystemAdministrator, StringComparison.Ordinal))
            {
                continue;
            }

            if (auth.Roles.Contains(RoleNames.SystemEmployee, StringComparison.Ordinal))
            {
                continue;
            }

            auth.Roles = auth.Roles + "," + RoleNames.SystemEmployee;
        }
    }
}
