using System.Security.Cryptography;
using System.Text;

namespace RadaTik.Security;

/// <summary>تجزئة رموز استعادة كلمة المرور مع الإبقاء على الرموز القديمة ذات الستة أرقام.</summary>
public static class PasswordResetCodeHasher
{
    public static string Hash(string code)
    {
        string normalized = (code ?? string.Empty).Trim();
        byte[] bytes = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
        return Convert.ToHexString(bytes);
    }

    public static bool Matches(string? stored, string? input)
    {
        if (string.IsNullOrWhiteSpace(stored) || string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        string candidate = input.Trim();
        if (stored.Length <= 6)
        {
            return string.Equals(stored, candidate, StringComparison.Ordinal);
        }

        string hashed = Hash(candidate);
        byte[] left = Encoding.UTF8.GetBytes(stored.ToUpperInvariant());
        byte[] right = Encoding.UTF8.GetBytes(hashed);
        return left.Length == right.Length && CryptographicOperations.FixedTimeEquals(left, right);
    }
}
