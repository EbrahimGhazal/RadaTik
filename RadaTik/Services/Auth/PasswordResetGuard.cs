using System.Security.Cryptography;
using Microsoft.Extensions.Caching.Memory;

namespace RadaTik.Services.Auth;

public interface IPasswordResetGuard
{
    TimeSpan CodeLifetime { get; }

    int MaxFailedCodeAttempts { get; }

    string GenerateNumericCode(int digits = 6);

    /// <summary>
    /// يستهلك حصة طلب لكل مفتاح (IP أو مستخدم). يعيد false عند تجاوز الحد.
    /// </summary>
    bool TryConsumeRequestQuota(string subjectKey, out TimeSpan retryAfter);

    bool RegisterFailedCodeAttempt(int requestId, out bool lockedOut);

    void ClearFailedCodeAttempts(int requestId);
}

/// <summary>
/// حماية استعادة كلمة المرور: رمز آمن، حد طلبات، وحد محاولات الكود.
/// </summary>
public sealed class PasswordResetGuard(IMemoryCache cache) : IPasswordResetGuard
{
    public const int DefaultMaxRequestsPerHour = 3;
    public const int DefaultMaxFailedCodeAttempts = 5;
    public static readonly TimeSpan DefaultCodeLifetime = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan QuotaWindow = TimeSpan.FromHours(1);

    public TimeSpan CodeLifetime => DefaultCodeLifetime;

    public int MaxFailedCodeAttempts => DefaultMaxFailedCodeAttempts;

    public string GenerateNumericCode(int digits = 6)
    {
        if (digits is < 4 or > 8)
        {
            digits = 6;
        }

        int min = (int)Math.Pow(10, digits - 1);
        int maxExclusive = (int)Math.Pow(10, digits);
        int value = RandomNumberGenerator.GetInt32(min, maxExclusive);
        return value.ToString();
    }

    public bool TryConsumeRequestQuota(string subjectKey, out TimeSpan retryAfter)
    {
        retryAfter = TimeSpan.Zero;
        if (string.IsNullOrWhiteSpace(subjectKey))
        {
            return true;
        }

        string cacheKey = "pwdreset:quota:" + subjectKey.Trim().ToLowerInvariant();
        QuotaBucket bucket = cache.GetOrCreate(cacheKey, entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = QuotaWindow;
            return new QuotaBucket { Count = 0, WindowStartedUtc = DateTime.UtcNow };
        }) ?? new QuotaBucket { Count = 0, WindowStartedUtc = DateTime.UtcNow };

        if (bucket.Count >= DefaultMaxRequestsPerHour)
        {
            DateTime expires = bucket.WindowStartedUtc.Add(QuotaWindow);
            retryAfter = expires > DateTime.UtcNow ? expires - DateTime.UtcNow : TimeSpan.FromMinutes(1);
            return false;
        }

        bucket.Count++;
        cache.Set(cacheKey, bucket, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = QuotaWindow
        });
        return true;
    }

    public bool RegisterFailedCodeAttempt(int requestId, out bool lockedOut)
    {
        string cacheKey = "pwdreset:attempts:" + requestId;
        int attempts = cache.GetOrCreate(cacheKey, entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = DefaultCodeLifetime;
            return 0;
        });

        attempts++;
        cache.Set(cacheKey, attempts, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = DefaultCodeLifetime
        });

        lockedOut = attempts >= DefaultMaxFailedCodeAttempts;
        return true;
    }

    public void ClearFailedCodeAttempts(int requestId)
    {
        cache.Remove("pwdreset:attempts:" + requestId);
    }

    private sealed class QuotaBucket
    {
        public int Count { get; set; }

        public DateTime WindowStartedUtc { get; set; }
    }
}
