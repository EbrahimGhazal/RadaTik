using RadaTik.Security;
using Xunit;

namespace RadaTik.Tests.Security;

public sealed class PasswordResetCodeHasherTests
{
    [Fact]
    public void Hash_IsStableAndDoesNotEqualPlainCode()
    {
        string hash = PasswordResetCodeHasher.Hash("123456");
        Assert.Equal(64, hash.Length);
        Assert.NotEqual("123456", hash);
        Assert.True(PasswordResetCodeHasher.Matches(hash, "123456"));
        Assert.False(PasswordResetCodeHasher.Matches(hash, "000000"));
    }

    [Fact]
    public void Matches_AcceptsLegacyPlainSixDigitCodes()
    {
        Assert.True(PasswordResetCodeHasher.Matches("654321", "654321"));
        Assert.False(PasswordResetCodeHasher.Matches("654321", "111111"));
    }
}
