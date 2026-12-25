using System.Net;
using System.Net.Sockets;

namespace RadaTik.Security;

/// <summary>
/// عنوان العميل الفعلي. يُؤخذ من الاتصال مباشرة، ولا يُقرأ X-Forwarded-For إلا إذا كان الاتصال قادماً من شبكة خاصة (وكيل أو Docker).
/// </summary>
public static class ClientIp
{
    public static string Resolve(HttpContext context)
    {
        IPAddress? remote = context.Connection.RemoteIpAddress;
        if (remote is not null && !IsPrivateOrLoopback(remote))
        {
            return Normalize(remote);
        }

        string? forwarded = context.Request.Headers["X-Forwarded-For"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(forwarded))
        {
            foreach (string part in forwarded.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (IPAddress.TryParse(part, out IPAddress? parsed))
                {
                    return Normalize(parsed);
                }
            }
        }

        return remote is null ? "unknown" : Normalize(remote);
    }

    private static string Normalize(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        return address.ToString();
    }

    private static bool IsPrivateOrLoopback(IPAddress address)
    {
        if (IPAddress.IsLoopback(address))
        {
            return true;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            byte[] bytes = address.GetAddressBytes();
            return bytes[0] == 10
                || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
                || (bytes[0] == 192 && bytes[1] == 168)
                || (bytes[0] == 100 && bytes[1] is >= 64 and <= 127);
        }

        return address.IsIPv6LinkLocal;
    }
}
