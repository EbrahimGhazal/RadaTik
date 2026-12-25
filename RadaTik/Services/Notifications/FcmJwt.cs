using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RadaTik.Services.Notifications;

public static class FcmJwt
{
    public static string CreateAssertion(string clientEmail, string privateKeyPem, DateTimeOffset now)
    {
        string header = Base64Url(Encoding.UTF8.GetBytes("""{"alg":"RS256","typ":"JWT"}"""));
        long iat = now.ToUnixTimeSeconds();
        long exp = now.AddMinutes(55).ToUnixTimeSeconds();
        string payloadJson = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["iss"] = clientEmail,
            ["sub"] = clientEmail,
            ["aud"] = "https://oauth2.googleapis.com/token",
            ["iat"] = iat,
            ["exp"] = exp,
            ["scope"] = "https://www.googleapis.com/auth/firebase.messaging"
        });
        string payload = Base64Url(Encoding.UTF8.GetBytes(payloadJson));
        string signingInput = header + "." + payload;

        using RSA rsa = RSA.Create();
        rsa.ImportFromPem(privateKeyPem);
        byte[] signature = rsa.SignData(
            Encoding.UTF8.GetBytes(signingInput),
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);
        return signingInput + "." + Base64Url(signature);
    }

    public static string Base64Url(byte[] data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
