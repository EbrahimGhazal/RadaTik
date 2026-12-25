using System.Security.Cryptography;
using RadaTik.Services.Notifications;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class FcmJwtTests
{
    [Fact]
    public void CreateAssertion_ReturnsThreePartJwt()
    {
        using RSA rsa = RSA.Create(2048);
        string pem = rsa.ExportRSAPrivateKeyPem();
        string jwt = FcmJwt.CreateAssertion("svc@example.iam.gserviceaccount.com", pem, DateTimeOffset.UtcNow);
        string[] parts = jwt.Split('.');
        Assert.Equal(3, parts.Length);
        Assert.All(parts, part => Assert.False(string.IsNullOrWhiteSpace(part)));
    }
}
