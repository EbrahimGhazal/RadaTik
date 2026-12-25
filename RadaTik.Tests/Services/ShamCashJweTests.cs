using System.Security.Cryptography;
using System.Text.Json;
using RadaTik.Services.Payments.ShamCash;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class ShamCashJweTests
{
    [Fact]
    public void EncryptDecrypt_RoundTripsPayload_AndClaims()
    {
        byte[] key = RandomNumberGenerator.GetBytes(32);
        string secret = Convert.ToBase64String(key);
        byte[] decoded = ShamCashJwe.DecodeSecretKey(secret);
        Assert.Equal(key, decoded);

        DateTimeOffset now = DateTimeOffset.UtcNow;
        var payload = new { billNo = "RT-1", amount = "100.50", currencyId = 2 };
        string token = ShamCashJwe.Encrypt(key, payload, now, ttlSeconds: 300);
        JsonElement root = ShamCashJwe.Decrypt(key, token, now, skewSeconds: 60);

        Assert.Equal("RT-1", root.GetProperty("billNo").GetString());
        Assert.Equal("100.50", root.GetProperty("amount").GetString());
        Assert.True(root.GetProperty("exp").GetInt64() > root.GetProperty("iat").GetInt64());
    }

    [Fact]
    public void EndpointUrl_MatchesElectronicPaymentPath()
    {
        string url = ShamCashEpayApiContract.EndpointUrl(
            "https://dev.shamlogix.tech/services/",
            ShamCashEpayApiContract.Endpoints.CreateBill);

        Assert.Equal(
            "https://dev.shamlogix.tech/services/api/ElectronicPayment/createBill",
            url);
    }
}
