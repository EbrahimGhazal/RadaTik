using RadaTik.Security;

namespace RadaTik.Services.MikroTik;

/// <summary>
/// كلمات مرور PPP على الراوتر تبقى النص الذي يستخدمه المشترك.
/// تشفير التطبيق (<c>enc::</c>) وتشفير TLS يخصّان التخزين ومسار الإدارة فقط، ولا يُكتبان على MikroTik.
/// </summary>
public static class MikroTikSecretPassword
{
    public static bool IsUsableRouterPassword(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        string trimmed = value.Trim();
        if (trimmed.StartsWith("enc::", StringComparison.Ordinal))
        {
            return false;
        }

        return trimmed.Any(ch => ch != '*');
    }

    public static string? ReadFromRouter(string? value) =>
        IsUsableRouterPassword(value) ? value!.Trim() : null;

    /// <summary>
    /// يفك تشفير قيمة التطبيق إن لزم، ويرفض أي ناتج ما زال مشفّراً أو مخفياً.
    /// </summary>
    public static string RequirePlaintextForRouter(string? stored)
    {
        string? plain = SensitiveDataProtector.ToPlaintext(stored);
        if (!IsUsableRouterPassword(plain))
        {
            throw new InvalidOperationException(
                "تعذر تجهيز كلمة مرور المشترك كنص صالح للراوتر. لن تُكتب قيمة مشفّرة أو مخفية على MikroTik.");
        }

        return plain!;
    }

    public static string? TryPlaintextForRouter(string? stored)
    {
        try
        {
            string? plain = SensitiveDataProtector.ToPlaintext(stored);
            return IsUsableRouterPassword(plain) ? plain : null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
