namespace RadaTik.Middleware;

/// <summary>
/// Blocks common probe paths and suspicious URL patterns early.
/// </summary>
public sealed class AttackSurfaceHardeningMiddleware(RequestDelegate next)
{
    private static readonly string[] BlockedExact =
    [
        "/.env",
        "/.git",
        "/.git/config",
        "/.svn",
        "/.hg",
        "/.docker",
        "/docker-compose.yml",
        "/web.config",
        "/appsettings.json",
        "/appsettings.production.json",
        "/appsettings.development.json",
        "/secrets.json",
        "/wp-login.php",
        "/wp-admin",
        "/xmlrpc.php",
        "/phpmyadmin",
        "/admin.php",
        "/actuator",
        "/server-status",
        "/.aws",
        "/.ssh"
    ];

    public async Task InvokeAsync(HttpContext context)
    {
        string path = context.Request.Path.Value ?? string.Empty;
        if (path.Length > 1)
        {
            string normalized = path.TrimEnd('/').ToLowerInvariant();
            foreach (string blocked in BlockedExact)
            {
                if (normalized.Equals(blocked, StringComparison.Ordinal) ||
                    normalized.StartsWith(blocked + "/", StringComparison.Ordinal))
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }
            }

            if (normalized.Contains("..") ||
                normalized.Contains("%2e%2e", StringComparison.Ordinal) ||
                normalized.Contains("/.", StringComparison.Ordinal))
            {
                // allow /.well-known
                if (!normalized.StartsWith("/.well-known", StringComparison.Ordinal))
                {
                    context.Response.StatusCode = StatusCodes.Status400BadRequest;
                    return;
                }
            }
        }

        await next(context);
    }
}
