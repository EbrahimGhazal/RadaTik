using RadaTik.Domain.Common;

namespace RadaTik.Domain.MikroTik;

/// <summary>نقطة اتصال MikroTik (مضيف + منفذ) ككائن قيمة.</summary>
public readonly record struct MikroTikServerEndpoint
{
    public string Host { get; }
    public int Port { get; }

    private MikroTikServerEndpoint(string host, int port)
    {
        Host = host;
        Port = port;
    }

    public static ServiceResult<MikroTikServerEndpoint> TryCreate(string? host, int port)
    {
        string normalized = (host ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return ServiceResult<MikroTikServerEndpoint>.Fail("مضيف السيرفر مطلوب.");
        }

        if (port is < 1 or > 65535)
        {
            return ServiceResult<MikroTikServerEndpoint>.Fail("منفذ السيرفر غير صالح.");
        }

        return ServiceResult<MikroTikServerEndpoint>.Ok(new MikroTikServerEndpoint(normalized, port));
    }

    public bool SameAs(string? otherHost, int otherPort) =>
        Port == otherPort
        && string.Equals(Host, (otherHost ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase);
}
