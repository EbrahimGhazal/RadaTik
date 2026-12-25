using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Primitives;

namespace RadaTik.Security;

/// <summary>
/// يمنع تقديم مجلد uploads عبر الملفات الثابتة العامة.
/// التقديم يتم لاحقاً عبر <c>ProtectedUploadsMiddleware</c> بعد المصادقة.
/// </summary>
public sealed class UploadsBlockingFileProvider(IFileProvider inner) : IFileProvider
{
    public IDirectoryContents GetDirectoryContents(string subpath)
    {
        if (IsUploadsPath(subpath))
        {
            return NotFoundDirectoryContents.Singleton;
        }

        return inner.GetDirectoryContents(subpath);
    }

    public IFileInfo GetFileInfo(string subpath)
    {
        if (IsUploadsPath(subpath))
        {
            return new NotFoundFileInfo(subpath);
        }

        return inner.GetFileInfo(subpath);
    }

    public IChangeToken Watch(string filter) => inner.Watch(filter);

    public static bool IsUploadsPath(string? subpath)
    {
        if (string.IsNullOrWhiteSpace(subpath))
        {
            return false;
        }

        string normalized = subpath.Replace('\\', '/').TrimStart('/');
        return normalized.Equals("uploads", StringComparison.OrdinalIgnoreCase)
            || normalized.StartsWith("uploads/", StringComparison.OrdinalIgnoreCase);
    }
}
