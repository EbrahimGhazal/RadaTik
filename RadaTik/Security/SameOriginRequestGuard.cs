namespace RadaTik.Security;

/// <summary>
/// حماية إضافية لطلبات JSON التي لا تحمل رمز Anti-Forgery:
/// ترفض POST عبر مواقع أخرى عبر Origin/Referer.
/// </summary>
public static class SameOriginRequestGuard
{
    public static bool IsSameOrigin(HttpRequest request)
    {
        string host = request.Host.Host;
        if (string.IsNullOrWhiteSpace(host))
        {
            return false;
        }

        string? origin = request.Headers.Origin.FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(origin)
            && Uri.TryCreate(origin, UriKind.Absolute, out Uri? originUri))
        {
            return string.Equals(originUri.Host, host, StringComparison.OrdinalIgnoreCase);
        }

        string? referer = request.Headers.Referer.FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(referer)
            && Uri.TryCreate(referer, UriKind.Absolute, out Uri? refererUri))
        {
            return string.Equals(refererUri.Host, host, StringComparison.OrdinalIgnoreCase);
        }

        // بعض عملاء الجوال/الـ fetch لا يرسلون Origin/Referer دائماً داخل نفس التطبيق.
        // عند غيابهما نسمح ونعتمد على ملفات تعريف الارتباط SameSite + المصادقة.
        return string.IsNullOrWhiteSpace(origin) && string.IsNullOrWhiteSpace(referer);
    }
}
