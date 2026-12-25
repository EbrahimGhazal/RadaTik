using System.Text;

namespace RadaTik.Services.MikroTikProgramming.RouterOs;

public static class RouterOsText
{
    public static string Quote(string? value)
    {
        string raw = value ?? string.Empty;
        return "\"" + raw.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
    }

    public static string Name(string? value, string fallback)
    {
        string trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return fallback;
        }

        var sb = new StringBuilder(trimmed.Length);
        foreach (char c in trimmed)
        {
            sb.Append(char.IsLetterOrDigit(c) || c is '.' or '_' or '-' ? c : '-');
        }

        string cleaned = sb.ToString().Trim('-');
        return cleaned.Length == 0 ? fallback : cleaned[..Math.Min(cleaned.Length, 32)];
    }

    public static string PlaceholderSecret(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "CHANGE-ME" : value.Trim();

    public static int PrefixLength(string? cidr, int fallback = 24)
    {
        if (string.IsNullOrWhiteSpace(cidr))
        {
            return fallback;
        }

        string[] parts = cidr.Split('/');
        return parts.Length == 2 && int.TryParse(parts[1], out int prefix) && prefix is >= 0 and <= 32
            ? prefix
            : fallback;
    }

    public static string NetworkCidr(string cidr)
    {
        string[] parts = cidr.Split('/');
        string[] oct = parts[0].Split('.');
        return oct.Length == 4 && parts.Length == 2
            ? $"{oct[0]}.{oct[1]}.{oct[2]}.0/{parts[1]}"
            : cidr;
    }
}
