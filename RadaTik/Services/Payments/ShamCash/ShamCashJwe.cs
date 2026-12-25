using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RadaTik.Services.Payments.ShamCash;

/// <summary>Direct JWE (dir + A256GCM) وفق مواصفات شام كاش Electronic Payment.</summary>
public static class ShamCashJwe
{
    private static readonly byte[] HeaderJson =
        Encoding.ASCII.GetBytes("""{"alg":"dir","enc":"A256GCM","cty":"json"}""");

    private static readonly string HeaderEncoded = Base64UrlEncode(HeaderJson);

    private const int IvBytes = 12;
    private const int TagBytes = 16;

    public static byte[] DecodeSecretKey(string secretKeyBase64)
    {
        byte[] raw;
        try
        {
            raw = Convert.FromBase64String(secretKeyBase64.Trim());
        }
        catch (FormatException ex)
        {
            throw new ShamCashEpayException("crypto", "secretKey is not valid base64", ex);
        }

        if (raw.Length != 32)
        {
            throw new ShamCashEpayException(
                "crypto",
                $"secretKey must decode to 32 bytes, got {raw.Length}");
        }

        return raw;
    }

    public static string Encrypt(byte[] key, object payload, DateTimeOffset now, int ttlSeconds)
    {
        long iat = now.ToUnixTimeSeconds();
        Dictionary<string, object?> envelope = ObjectToDictionary(payload);
        envelope["iat"] = iat;
        envelope["exp"] = iat + ttlSeconds;

        byte[] plain = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(envelope));
        byte[] iv = RandomNumberGenerator.GetBytes(IvBytes);
        byte[] cipher = new byte[plain.Length];
        byte[] tag = new byte[TagBytes];

        using AesGcm aes = new(key, TagBytes);
        aes.Encrypt(iv, plain, cipher, tag, Encoding.ASCII.GetBytes(HeaderEncoded));

        return $"{HeaderEncoded}..{Base64UrlEncode(iv)}.{Base64UrlEncode(cipher)}.{Base64UrlEncode(tag)}";
    }

    public static JsonElement Decrypt(byte[] key, string token, DateTimeOffset now, int skewSeconds)
    {
        string[] parts = token.Split('.');
        if (parts.Length != 5)
        {
            throw new ShamCashEpayException("crypto", "JWE must have 5 parts");
        }

        if (parts[1].Length != 0)
        {
            throw new ShamCashEpayException("crypto", "JWE encrypted key must be empty for alg=dir");
        }

        byte[] iv = Base64UrlDecode(parts[2]);
        byte[] cipher = Base64UrlDecode(parts[3]);
        byte[] tag = Base64UrlDecode(parts[4]);
        if (iv.Length != IvBytes || tag.Length != TagBytes)
        {
            throw new ShamCashEpayException("crypto", "JWE IV/tag length invalid");
        }

        byte[] plain = new byte[cipher.Length];
        try
        {
            using AesGcm aes = new(key, TagBytes);
            // AAD is the header exactly as received
            aes.Decrypt(iv, cipher, tag, plain, Encoding.ASCII.GetBytes(parts[0]));
        }
        catch (CryptographicException ex)
        {
            throw new ShamCashEpayException(
                "crypto",
                "JWE authentication failed (wrong key or tampered token)",
                ex);
        }

        JsonElement root;
        try
        {
            root = JsonSerializer.Deserialize<JsonElement>(Encoding.UTF8.GetString(plain));
        }
        catch (JsonException ex)
        {
            throw new ShamCashEpayException("crypto", "JWE payload is not JSON", ex);
        }

        VerifyClaims(root, now, skewSeconds);
        return root;
    }

    public static void VerifyClaims(JsonElement payload, DateTimeOffset now, int skewSeconds)
    {
        if (!payload.TryGetProperty("exp", out JsonElement expEl) ||
            expEl.ValueKind != JsonValueKind.Number)
        {
            throw new ShamCashEpayException("crypto", "JWE payload is missing exp");
        }

        long exp = expEl.GetInt64();
        long nowSec = now.ToUnixTimeSeconds();
        if (nowSec > exp + skewSeconds)
        {
            throw new ShamCashEpayException("crypto", "JWE payload has expired");
        }

        if (payload.TryGetProperty("iat", out JsonElement iatEl) &&
            iatEl.ValueKind == JsonValueKind.Number &&
            iatEl.GetInt64() > nowSec + skewSeconds)
        {
            throw new ShamCashEpayException("crypto", "JWE payload is issued in the future");
        }
    }

    private static Dictionary<string, object?> ObjectToDictionary(object payload)
    {
        string json = JsonSerializer.Serialize(payload);
        Dictionary<string, JsonElement>? map =
            JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json);
        Dictionary<string, object?> result = new(StringComparer.Ordinal);
        if (map == null)
        {
            return result;
        }

        foreach ((string key, JsonElement value) in map)
        {
            result[key] = value.ValueKind switch
            {
                JsonValueKind.String => value.GetString(),
                JsonValueKind.Number when value.TryGetInt64(out long l) => l,
                JsonValueKind.Number => value.GetDecimal(),
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.Null => null,
                _ => value.GetRawText()
            };
        }

        return result;
    }

    private static string Base64UrlEncode(byte[] data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] Base64UrlDecode(string input)
    {
        string s = input.Replace('-', '+').Replace('_', '/');
        switch (s.Length % 4)
        {
            case 2: s += "=="; break;
            case 3: s += "="; break;
        }

        return Convert.FromBase64String(s);
    }
}

public sealed class ShamCashEpayException : Exception
{
    public string Kind { get; }
    public int? Code { get; }
    public int? HttpStatus { get; }

    public ShamCashEpayException(
        string kind,
        string message,
        Exception? inner = null,
        int? code = null,
        int? httpStatus = null)
        : base(message, inner)
    {
        Kind = kind;
        Code = code;
        HttpStatus = httpStatus;
    }
}
