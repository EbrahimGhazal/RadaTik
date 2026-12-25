namespace RadaTik.Middleware;

/// <summary>
/// Adds baseline security headers for all HTTP responses.
/// </summary>
public sealed class SecurityHeadersMiddleware
{
    private readonly RequestDelegate _next;
    private readonly IWebHostEnvironment _environment;
    private readonly bool _enforceCsp;
    private readonly bool _enableReportOnly;
    private readonly string _cspReportEndpoint;
    private const string CspReportGroupName = "csp-endpoint";

    public SecurityHeadersMiddleware(RequestDelegate next, IWebHostEnvironment environment, IConfiguration configuration)
    {
        _next = next;
        _environment = environment;
        _enforceCsp = configuration.GetValue<bool>("Security:Csp:Enforce");
        _enableReportOnly = configuration.GetValue("Security:Csp:EnableReportOnly", true);
        _cspReportEndpoint = configuration.GetValue<string>("Security:Csp:ReportEndpoint")
            ?? "/api/security/csp-reports";
    }

    public async Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;

            headers.TryAdd("X-Content-Type-Options", "nosniff");
            headers.TryAdd("X-Frame-Options", "DENY");
            headers.TryAdd("Referrer-Policy", "strict-origin-when-cross-origin");
            headers.TryAdd("Cross-Origin-Opener-Policy", "same-origin");
            headers.TryAdd("Cross-Origin-Resource-Policy", "same-origin");
            headers.TryAdd("X-Permitted-Cross-Domain-Policies", "none");
            headers.TryAdd("X-DNS-Prefetch-Control", "off");
            headers.TryAdd("Permissions-Policy", "camera=(), microphone=(self), geolocation=(self), payment=(), usb=()");

            var reportToHeader = $$"""
                {"group":"{{CspReportGroupName}}","max_age":10886400,"endpoints":[{"url":"{{_cspReportEndpoint}}"}]}
                """;
            headers.TryAdd("Report-To", reportToHeader);

            // Styles/scripts still need unsafe-inline for Razor/Bootstrap legacy pages, but:
            // - block eval
            // - block inline event-handler attributes (onclick=...) via script-src-attr
            // - lock base/object/frame ancestors
            string upgradeDirective = _enforceCsp ? "upgrade-insecure-requests; " : string.Empty;
            var cspPolicy =
                "default-src 'self'; " +
                "base-uri 'self'; " +
                "object-src 'none'; " +
                "frame-ancestors 'none'; " +
                "frame-src 'self'; " +
                "form-action 'self'; " +
                "img-src 'self' data: blob: https://*.tile.openstreetmap.org https://tile.openstreetmap.org https://server.arcgisonline.com https://*.arcgisonline.com; " +
                "media-src 'self' blob:; " +
                "worker-src 'self' blob:; " +
                "manifest-src 'self'; " +
                "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com https://cdnjs.cloudflare.com https://cdn.jsdelivr.net https://cdn.datatables.net; " +
                "script-src 'self' 'unsafe-inline' https://cdnjs.cloudflare.com https://cdn.jsdelivr.net https://code.jquery.com https://cdn.datatables.net; " +
                "script-src-attr 'none'; " +
                "font-src 'self' data: https://fonts.gstatic.com https://cdnjs.cloudflare.com https://cdn.jsdelivr.net; " +
                "connect-src 'self' ws: wss:; " +
                upgradeDirective +
                $"report-uri {_cspReportEndpoint}; " +
                $"report-to {CspReportGroupName};";

            // Enforced CSP already reports via report-uri/report-to. Sending the same
            // policy again as Report-Only doubles response headers and can trip nginx
            // "upstream sent too big header" (Cloudflare 502) after auth cookie refresh.
            if (_enableReportOnly && !_enforceCsp)
            {
                headers.TryAdd("Content-Security-Policy-Report-Only", cspPolicy);
            }

            if (_enforceCsp)
            {
                headers.TryAdd("Content-Security-Policy", cspPolicy);
            }

            if (!_environment.IsDevelopment())
            {
                headers.TryAdd("Strict-Transport-Security", "max-age=63072000; includeSubDomains; preload");
            }

            return Task.CompletedTask;
        });

        await _next(context);
    }
}
