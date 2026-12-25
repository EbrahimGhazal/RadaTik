using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using RadaTik.Models;

namespace RadaTik.Security;

/// <summary>
/// Trusted-device remember for 2FA.
/// Radical design for Cloudflare/mobile:
/// 1) Never write the cookie on the LoginWith2fa POST (auth cookies alone can already saturate Set-Cookie).
/// 2) Queue a short-lived pending ticket, apply a tiny HMAC cookie on the next GET.
/// </summary>
public sealed class TwoFactorDeviceRememberCookie
{
    public const string CookieName = "rtk_td";
    public const string PendingQueryKey = "rtk_td";
    private const string PendingCachePrefix = "2fa-td-pending:";
    private const byte Version = 1;

    private readonly byte[] _hmacKey;
    private readonly IMemoryCache _cache;
    private readonly IConfiguration _configuration;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<TwoFactorDeviceRememberCookie> _logger;

    public TwoFactorDeviceRememberCookie(
        IMemoryCache cache,
        IConfiguration configuration,
        IHostEnvironment environment,
        ILogger<TwoFactorDeviceRememberCookie> logger)
    {
        _cache = cache;
        _configuration = configuration;
        _environment = environment;
        _logger = logger;
        _hmacKey = DeriveKey(configuration, environment, logger);
    }

    /// <summary>Queue remember-after-redirect. Returns opaque ticket for query string.</summary>
    public string QueuePending(ApplicationUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (!CanRememberDevices(_configuration, _environment))
        {
            return string.Empty;
        }

        string ticket = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        int days = TwoFactorPolicy.ResolveRememberDeviceDays(_configuration);
        _cache.Set(
            PendingCachePrefix + ticket,
            new PendingRemember(user.Id, user.SecurityStamp ?? string.Empty, days),
            new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5)
            });
        return ticket;
    }

    /// <summary>
    /// If request has pending ticket and user matches, set compact cookie and return cleaned path+query without the ticket.
    /// </summary>
    public bool TryConsumePendingAndSetCookie(HttpContext httpContext, string userId, string? securityStamp)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        if (!httpContext.Request.Query.TryGetValue(PendingQueryKey, out var ticketValues))
        {
            return false;
        }

        string ticket = ticketValues.ToString();
        if (string.IsNullOrWhiteSpace(ticket)
            || !_cache.TryGetValue(PendingCachePrefix + ticket, out PendingRemember? pending)
            || pending == null
            || !string.Equals(pending.UserId, userId, StringComparison.Ordinal))
        {
            return false;
        }

        _cache.Remove(PendingCachePrefix + ticket);

        try
        {
            Remember(httpContext, pending.UserId, pending.SecurityStamp, pending.Days);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed applying deferred trusted-device cookie for {UserId}", userId);
            return false;
        }

        return true;
    }

    public static string StripPendingQuery(HttpRequest request)
    {
        var pairs = request.Query
            .Where(kv => !string.Equals(kv.Key, PendingQueryKey, StringComparison.OrdinalIgnoreCase))
            .SelectMany(kv => kv.Value.Select(v => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(v ?? string.Empty)}"))
            .ToArray();
        string path = request.Path.HasValue ? request.Path.Value! : "/";
        return pairs.Length == 0 ? path : path + "?" + string.Join("&", pairs);
    }

    public void Remember(HttpContext httpContext, ApplicationUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        int days = TwoFactorPolicy.ResolveRememberDeviceDays(_configuration);
        Remember(httpContext, user.Id, user.SecurityStamp ?? string.Empty, days);
    }

    public void Remember(HttpContext httpContext, string userId, string securityStamp, int days)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        if (string.IsNullOrWhiteSpace(userId) || !CanRememberDevices(_configuration, _environment))
        {
            return;
        }

        days = days < 1 ? TwoFactorPolicy.DefaultRememberDeviceDays : Math.Min(days, 365);
        long expiresUnix = DateTimeOffset.UtcNow.AddDays(days).ToUnixTimeSeconds();
        string token = BuildToken(userId, securityStamp ?? string.Empty, expiresUnix);
        CookieOptions options = BuildOptions(httpContext.Request, DateTimeOffset.UtcNow.AddDays(days));
        httpContext.Response.Cookies.Append(CookieName, token, options);
        // Remove legacy Identity / previous large cookies so mobile clients do not keep growing jar.
        httpContext.Response.Cookies.Delete(".RadaTik.TrustedDevice", options);
        httpContext.Response.Cookies.Delete(".RadaTik.2FARemember", options);
        _logger.LogInformation("Trusted 2FA device cookie set for {UserId} ({Days}d, deferred-safe)", userId, days);
    }

    public bool IsRemembered(HttpContext httpContext, ApplicationUser user)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(user);

        if (!httpContext.Request.Cookies.TryGetValue(CookieName, out string? raw)
            || string.IsNullOrWhiteSpace(raw))
        {
            // Legacy cookie name from earlier deploy.
            if (!httpContext.Request.Cookies.TryGetValue(".RadaTik.TrustedDevice", out raw)
                || string.IsNullOrWhiteSpace(raw))
            {
                return false;
            }
        }

        return TryValidate(raw, user.Id, user.SecurityStamp ?? string.Empty);
    }

    public void Forget(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        CookieOptions options = BuildOptions(httpContext.Request, DateTimeOffset.UnixEpoch);
        httpContext.Response.Cookies.Delete(CookieName, options);
        httpContext.Response.Cookies.Delete(".RadaTik.TrustedDevice", options);
        httpContext.Response.Cookies.Delete(".RadaTik.2FARemember", options);
    }

    public static string AppendTicketToUrl(string url, string ticket)
    {
        if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(ticket))
        {
            return url;
        }

        string sep = url.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        return url + sep + PendingQueryKey + "=" + Uri.EscapeDataString(ticket);
    }

    private bool TryValidate(string raw, string userId, string securityStamp)
    {
        try
        {
            string[] parts = raw.Split('.', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 5 || parts[0] != "v1")
            {
                return false;
            }

            string cookieUserId = FromBase64Url(parts[1]);
            if (!string.Equals(cookieUserId, userId, StringComparison.Ordinal))
            {
                return false;
            }

            if (!long.TryParse(FromBase64Url(parts[2]), out long expiresUnix)
                || DateTimeOffset.UtcNow.ToUnixTimeSeconds() > expiresUnix)
            {
                return false;
            }

            byte[] stampHash = SHA256.HashData(Encoding.UTF8.GetBytes(securityStamp));
            byte[] cookieStamp = Convert.FromBase64String(PadBase64(parts[3]));
            if (cookieStamp.Length < 8
                || !CryptographicOperations.FixedTimeEquals(stampHash.AsSpan(0, 8), cookieStamp.AsSpan(0, 8)))
            {
                return false;
            }

            byte[] expectedMac = ComputeMac(cookieUserId, expiresUnix, stampHash.AsSpan(0, 8));
            byte[] actualMac = Convert.FromBase64String(PadBase64(parts[4]));
            return actualMac.Length == expectedMac.Length
                && CryptographicOperations.FixedTimeEquals(expectedMac, actualMac);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Trusted 2FA device cookie rejected");
            return false;
        }
    }

    private string BuildToken(string userId, string securityStamp, long expiresUnix)
    {
        byte[] stampHash = SHA256.HashData(Encoding.UTF8.GetBytes(securityStamp));
        ReadOnlySpan<byte> stamp8 = stampHash.AsSpan(0, 8);
        byte[] mac = ComputeMac(userId, expiresUnix, stamp8);
        return string.Join('.',
            "v1",
            ToBase64Url(Encoding.UTF8.GetBytes(userId)),
            ToBase64Url(Encoding.UTF8.GetBytes(expiresUnix.ToString())),
            ToBase64Url(stamp8.ToArray()),
            ToBase64Url(mac));
    }

    private byte[] ComputeMac(string userId, long expiresUnix, ReadOnlySpan<byte> stamp8)
    {
        byte[] payload = Encoding.UTF8.GetBytes($"{Version}|{userId}|{expiresUnix}|");
        byte[] full = new byte[payload.Length + 8];
        Buffer.BlockCopy(payload, 0, full, 0, payload.Length);
        stamp8.CopyTo(full.AsSpan(payload.Length));
        return HMACSHA256.HashData(_hmacKey, full);
    }

    private static CookieOptions BuildOptions(HttpRequest request, DateTimeOffset expires)
    {
        // Always Secure: Cloudflare terminates TLS; mobile WebViews drop non-Secure cookies on https:// pages.
        _ = request;
        return new CookieOptions
        {
            HttpOnly = true,
            IsEssential = true,
            SameSite = SameSiteMode.Lax,
            Secure = true,
            Path = "/",
            Expires = expires,
            MaxAge = expires <= DateTimeOffset.UtcNow
                ? TimeSpan.Zero
                : expires - DateTimeOffset.UtcNow
        };
    }

    internal static bool CanRememberDevices(IConfiguration configuration, IHostEnvironment environment)
    {
        if (!string.IsNullOrWhiteSpace(configuration["Security:TwoFactor:DeviceHmacKey"]))
        {
            return true;
        }

        return environment.IsDevelopment() || environment.IsEnvironment("Testing");
    }

    private static byte[] DeriveKey(
        IConfiguration configuration,
        IHostEnvironment environment,
        ILogger logger)
    {
        string? configured = configuration["Security:TwoFactor:DeviceHmacKey"];
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return SHA256.HashData(Encoding.UTF8.GetBytes(configured.Trim()));
        }

        if (environment.IsDevelopment() || environment.IsEnvironment("Testing"))
        {
            logger.LogWarning("Security:TwoFactor:DeviceHmacKey is empty; using a development-only fallback key.");
            return SHA256.HashData(Encoding.UTF8.GetBytes("RadaTik.TwoFactor.TrustedDevice.v1.development-only"));
        }

        logger.LogCritical(
            "Security:TwoFactor:DeviceHmacKey is empty in {Environment}. Trusted-device cookies are disabled.",
            environment.EnvironmentName);
        return RandomNumberGenerator.GetBytes(32);
    }

    private static string ToBase64Url(byte[] data)
        => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string FromBase64Url(string value)
    {
        string padded = PadBase64(value);
        return Encoding.UTF8.GetString(Convert.FromBase64String(padded));
    }

    private static string PadBase64(string value)
    {
        string s = value.Replace('-', '+').Replace('_', '/');
        switch (s.Length % 4)
        {
            case 2: s += "=="; break;
            case 3: s += "="; break;
        }
        return s;
    }

    private sealed record PendingRemember(string UserId, string SecurityStamp, int Days);
}
