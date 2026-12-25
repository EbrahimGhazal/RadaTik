using Microsoft.Extensions.Caching.Memory;
using RadaTik.Services.Auth;
using Xunit;

namespace RadaTik.Tests.Services.Auth;

public class PasswordResetGuardTests
{
    [Fact]
    public void GenerateNumericCode_IsSixDigits()
    {
        PasswordResetGuard guard = CreateGuard();
        string code = guard.GenerateNumericCode();
        Assert.Equal(6, code.Length);
        Assert.True(int.TryParse(code, out int value));
        Assert.InRange(value, 100000, 999999);
    }

    [Fact]
    public void TryConsumeRequestQuota_BlocksAfterLimit()
    {
        PasswordResetGuard guard = CreateGuard();
        for (int i = 0; i < PasswordResetGuard.DefaultMaxRequestsPerHour; i++)
        {
            Assert.True(guard.TryConsumeRequestQuota("user:test", out _));
        }

        Assert.False(guard.TryConsumeRequestQuota("user:test", out TimeSpan retryAfter));
        Assert.True(retryAfter > TimeSpan.Zero);
    }

    [Fact]
    public void RegisterFailedCodeAttempt_LocksAfterMax()
    {
        PasswordResetGuard guard = CreateGuard();
        bool locked = false;
        for (int i = 0; i < PasswordResetGuard.DefaultMaxFailedCodeAttempts; i++)
        {
            guard.RegisterFailedCodeAttempt(42, out locked);
        }

        Assert.True(locked);
    }

    private static PasswordResetGuard CreateGuard() =>
        new(new MemoryCache(new MemoryCacheOptions()));
}
