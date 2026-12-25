using System.Globalization;
using System.Text;

namespace RadaTik.Services.MikroTik;

/// <summary>
/// اسم ملف النسخة على حاسب المستخدم: نوع السيرفر_اسم السيرفر_تاريخ النسخ.
/// الاسم على الراوتر يبقى لاتينياً قصيراً حتى لا يرفضه RouterOS.
/// </summary>
public static class MikroTikBackupNames
{
    public const string FallbackServerType = "MikroTik";

    public static string BuildDownloadFileName(string? serverType, string? serverName, DateTime backupAt)
    {
        string type = SanitizePart(serverType, FallbackServerType);
        string name = SanitizePart(serverName, "server");
        string date = backupAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return $"{type}_{name}_{date}.backup";
    }

    public static string BuildRouterFileStem(int serverId, DateTime backupAt)
    {
        return FormattableString.Invariant($"radatik-{serverId}-{backupAt:yyyyMMddHHmmss}");
    }

    public static string SanitizePart(string? value, string fallback)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        var builder = new StringBuilder(value.Length);
        bool lastSeparator = false;
        foreach (char c in value.Trim())
        {
            if (char.IsLetterOrDigit(c) || c == '+')
            {
                builder.Append(c);
                lastSeparator = false;
                continue;
            }

            if (c is ' ' or '_' or '-' or '.' or '/')
            {
                if (!lastSeparator && builder.Length > 0)
                {
                    builder.Append('_');
                    lastSeparator = true;
                }
            }
        }

        string result = builder.ToString().Trim('_');
        if (result.Length > 40)
        {
            result = result[..40].Trim('_');
        }

        return result.Length == 0 ? fallback : result;
    }
}
