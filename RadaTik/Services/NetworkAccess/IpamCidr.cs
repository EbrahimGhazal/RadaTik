using System.Net;
using System.Net.Sockets;

namespace RadaTik.Services.NetworkAccess;

/// <summary>حساب شبكات IPv4 لسجل العناوين.</summary>
public static class IpamCidr
{
    public static bool TryNormalize(string? cidr, out string normalized, out string error)
    {
        normalized = string.Empty;
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(cidr))
        {
            error = "أدخل الشبكة بصيغة مثل 10.10.0.0/24.";
            return false;
        }

        string[] parts = cidr.Trim().Split('/');
        if (parts.Length != 2
            || !IPAddress.TryParse(parts[0], out IPAddress? address)
            || address.AddressFamily != AddressFamily.InterNetwork
            || !int.TryParse(parts[1], out int prefix)
            || prefix is < 8 or > 30)
        {
            error = "الشبكة يجب أن تكون IPv4 ببادئة بين 8 و 30.";
            return false;
        }

        uint ip = ToUInt(address);
        uint mask = PrefixMask(prefix);
        uint network = ip & mask;
        normalized = $"{FromUInt(network)}/{prefix}";
        return true;
    }

    public static bool Contains(string cidr, string? address)
    {
        if (!TryNormalize(cidr, out string normalized, out _)
            || !IPAddress.TryParse(address, out IPAddress? ip)
            || ip.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }

        string[] parts = normalized.Split('/');
        uint network = ToUInt(IPAddress.Parse(parts[0]));
        uint mask = PrefixMask(int.Parse(parts[1]));
        return (ToUInt(ip) & mask) == network;
    }

    public static bool IsUsableHost(string cidr, string? address)
    {
        if (!Contains(cidr, address) || !TryNormalize(cidr, out string normalized, out _))
        {
            return false;
        }

        string[] parts = normalized.Split('/');
        int prefix = int.Parse(parts[1]);
        uint network = ToUInt(IPAddress.Parse(parts[0]));
        uint host = ToUInt(IPAddress.Parse(address!));
        uint broadcast = network | ~PrefixMask(prefix);
        return host != network && host != broadcast;
    }

    public static string? NextFree(string cidr, IEnumerable<string> used, string? gateway, int scanLimit = 4096)
    {
        if (!TryNormalize(cidr, out string normalized, out _))
        {
            return null;
        }

        HashSet<string> taken = new(used.Where(a => !string.IsNullOrWhiteSpace(a)), StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(gateway))
        {
            taken.Add(gateway.Trim());
        }

        string[] parts = normalized.Split('/');
        int prefix = int.Parse(parts[1]);
        uint network = ToUInt(IPAddress.Parse(parts[0]));
        uint broadcast = network | ~PrefixMask(prefix);
        int scanned = 0;
        for (uint host = network + 1; host < broadcast && scanned < scanLimit; host++, scanned++)
        {
            string candidate = FromUInt(host);
            if (!taken.Contains(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private static uint PrefixMask(int prefix) => prefix == 0 ? 0 : uint.MaxValue << (32 - prefix);

    private static uint ToUInt(IPAddress address)
    {
        byte[] bytes = address.GetAddressBytes();
        return ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | bytes[3];
    }

    private static string FromUInt(uint value) =>
        $"{(value >> 24) & 255}.{(value >> 16) & 255}.{(value >> 8) & 255}.{value & 255}";
}
