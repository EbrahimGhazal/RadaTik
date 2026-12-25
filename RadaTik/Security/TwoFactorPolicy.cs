namespace RadaTik.Security;

/// <summary>
/// Authenticator 2FA policy. Opt-in by default (EnforceForRoles empty).
/// Populate Security:TwoFactor:EnforceForRoles only when forcing setup for specific roles.
/// </summary>
public static class TwoFactorPolicy
{
    public const string SessionPendingReturnUrl = "TwoFactor.PendingReturnUrl";
    public const int DefaultRememberDeviceDays = 90;

    public static IReadOnlyList<string> ResolveEnforcedRoles(IConfiguration configuration)
    {
        string[]? configured = configuration.GetSection("Security:TwoFactor:EnforceForRoles").Get<string[]>();
        if (configured is null)
        {
            return [];
        }

        return configured
            .Where(role => !string.IsNullOrWhiteSpace(role))
            .Select(role => role.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public static int ResolveRememberDeviceDays(IConfiguration configuration)
    {
        int days = configuration.GetValue("Security:TwoFactor:RememberDeviceDays", DefaultRememberDeviceDays);
        return days < 1 ? DefaultRememberDeviceDays : Math.Min(days, 365);
    }

    public static bool IsRoleEnforced(IEnumerable<string> userRoles, IReadOnlyList<string> enforcedRoles)
    {
        if (enforcedRoles.Count == 0)
        {
            return false;
        }

        foreach (string role in userRoles)
        {
            if (enforcedRoles.Any(enforced => string.Equals(enforced, role, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        return false;
    }
}
