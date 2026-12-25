using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace RadaTik.Security;

public static class AbuseProtectionExtensions
{
    public const string SensitiveAuthPolicy = "sensitive-auth";
    public const string PublicFormPolicy = "public-form";
    public const string CspReportPolicy = "csp-report";
    public const string ApiWritePolicy = "api-write";

    public static IServiceCollection AddAbuseProtection(this IServiceCollection services)
    {
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = WriteRejectionAsync;

            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
                RateLimitPartition.GetFixedWindowLimiter(
                    "global:" + ClientIp.Resolve(httpContext),
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 180,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    }));

            options.AddPolicy(SensitiveAuthPolicy, httpContext =>
                RateLimitPartition.GetFixedWindowLimiter(
                    "auth:" + ClientIp.Resolve(httpContext),
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 10,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    }));

            options.AddPolicy(PublicFormPolicy, httpContext =>
                RateLimitPartition.GetFixedWindowLimiter(
                    "form:" + ClientIp.Resolve(httpContext),
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 4,
                        Window = TimeSpan.FromMinutes(10),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    }));

            options.AddPolicy(CspReportPolicy, httpContext =>
                RateLimitPartition.GetFixedWindowLimiter(
                    "csp:" + ClientIp.Resolve(httpContext),
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 20,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    }));

            options.AddPolicy(ApiWritePolicy, httpContext =>
                RateLimitPartition.GetFixedWindowLimiter(
                    "apiw:" + ClientIp.Resolve(httpContext),
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 60,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    }));
        });

        return services;
    }

    private static async ValueTask WriteRejectionAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        HttpResponse response = context.HttpContext.Response;
        response.StatusCode = StatusCodes.Status429TooManyRequests;

        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out TimeSpan retryAfter))
        {
            int seconds = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds));
            response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
        }

        string accept = context.HttpContext.Request.Headers.Accept.ToString();
        bool wantsJson = context.HttpContext.Request.Path.StartsWithSegments("/api")
            || accept.Contains("application/json", StringComparison.OrdinalIgnoreCase);

        if (wantsJson)
        {
            response.ContentType = "application/json; charset=utf-8";
            await response.WriteAsync(
                "{\"ok\":false,\"message\":\"تم تجاوز عدد المحاولات المسموحة. حاول مرة أخرى بعد قليل.\"}",
                cancellationToken);
            return;
        }

        response.ContentType = "text/html; charset=utf-8";
        await response.WriteAsync(
            """
            <!DOCTYPE html>
            <html lang="ar" dir="rtl">
            <head><meta charset="utf-8"><meta name="robots" content="noindex"><title>محاولات كثيرة</title></head>
            <body style="font-family:Tajawal,sans-serif;padding:2rem;line-height:1.7">
            <h1>تم تجاوز عدد المحاولات</h1>
            <p>أُوقف الإرسال مؤقتاً لحماية الحسابات من المحاولات الآلية. انتظر قليلاً ثم أعد المحاولة.</p>
            </body>
            </html>
            """,
            cancellationToken);
    }
}
