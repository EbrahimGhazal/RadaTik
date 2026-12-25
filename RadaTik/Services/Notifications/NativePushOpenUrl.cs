using RadaTik.Security;

namespace RadaTik.Services.Notifications;

public static class NativePushOpenUrl
{
    public static string ForRoles(IEnumerable<string> roles)
    {
        HashSet<string> set = roles.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (set.Contains(RoleNames.Client))
        {
            return "/clientPortal/Notifications";
        }

        if (set.Contains(RoleNames.CollectionPoint))
        {
            return "/collectionPoint/dashboard";
        }

        if (set.Contains(RoleNames.CompanyEmployee) || set.Contains(RoleNames.EmployeeLegacy))
        {
            return "/employee/notifications";
        }

        if (set.Contains(RoleNames.NetworkAdministrator))
        {
            return "/networkManager/notifications";
        }

        if (set.Contains(RoleNames.SystemAdministrator) || set.Contains(RoleNames.SystemEmployee))
        {
            return "/systemAdmin/notifications";
        }

        return "/";
    }
}
