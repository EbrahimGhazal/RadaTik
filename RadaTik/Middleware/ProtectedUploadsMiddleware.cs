using Microsoft.AspNetCore.StaticFiles;
using RadaTik.Security;

namespace RadaTik.Middleware;

/// <summary>
/// يقدّم ملفات /uploads بعد المصادقة ونطاق الشبكة.
/// الشعارات ورموز شام كاش تبقى عامة، والملفات الخاصة تتطلب جلسة وملكية الشركة.
/// </summary>
public sealed class ProtectedUploadsMiddleware(RequestDelegate next, IWebHostEnvironment environment)
{
    private static readonly HashSet<string> PublicFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "networks",
        "shamcash-qr"
    };

    private static readonly FileExtensionContentTypeProvider ContentTypes = new();

    public async Task InvokeAsync(HttpContext context, IUploadedFileAccess uploadedFileAccess)
    {
        PathString path = context.Request.Path;
        if (!path.StartsWithSegments("/uploads", StringComparison.OrdinalIgnoreCase, out PathString remaining))
        {
            await next(context);
            return;
        }

        if (!HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method))
        {
            context.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
            return;
        }

        string relative = remaining.Value?.Trim('/') ?? string.Empty;
        if (string.IsNullOrWhiteSpace(relative) ||
            relative.Contains("..", StringComparison.Ordinal) ||
            relative.Contains('\\', StringComparison.Ordinal))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        string folder = relative.Split('/', 2)[0];
        bool isPublic = PublicFolders.Contains(folder);
        if (!isPublic && context.User?.Identity?.IsAuthenticated != true)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        if (!isPublic &&
            !await uploadedFileAccess.CanReadAsync(relative, context.User, context.RequestAborted))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        string webRoot = environment.WebRootPath ?? string.Empty;
        string uploadsRoot = Path.GetFullPath(Path.Combine(webRoot, "uploads"));
        string fullPath = Path.GetFullPath(Path.Combine(uploadsRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!fullPath.StartsWith(uploadsRoot, StringComparison.OrdinalIgnoreCase) || !File.Exists(fullPath))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        if (!ContentTypes.TryGetContentType(fullPath, out string? contentType))
        {
            contentType = "application/octet-stream";
        }

        context.Response.ContentType = contentType;
        context.Response.Headers.CacheControl = isPublic ? "public,max-age=3600" : "private,no-store";
        if (HttpMethods.IsHead(context.Request.Method))
        {
            context.Response.ContentLength = new FileInfo(fullPath).Length;
            return;
        }

        await context.Response.SendFileAsync(fullPath);
    }
}
