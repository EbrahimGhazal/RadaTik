using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace RadaTik.Services.Traffic;

/// <summary>Pure evaluation helpers for sustained traffic averages.</summary>
public static class TrafficAlertEvaluator
{
    public const int ServerMinSamples = 3;
    public const int InterfaceMinSamples = 2;

    public static bool TryEvaluate(
        IReadOnlyList<(double RxBps, double TxBps)> samples,
        TrafficAlertThresholds thresholds,
        int minSamples,
        out bool rxExceeded,
        out bool txExceeded,
        out double avgRxBps,
        out double avgTxBps)
    {
        rxExceeded = false;
        txExceeded = false;
        avgRxBps = 0d;
        avgTxBps = 0d;

        if (!thresholds.IsActive || samples.Count < minSamples)
        {
            return false;
        }

        avgRxBps = samples.Average(s => s.RxBps);
        avgTxBps = samples.Average(s => s.TxBps);
        rxExceeded = thresholds.RxWarnBps > 0d && avgRxBps >= thresholds.RxWarnBps;
        txExceeded = thresholds.TxWarnBps > 0d && avgTxBps >= thresholds.TxWarnBps;
        return rxExceeded || txExceeded;
    }

    public static TimeSpan ResolveSustainWindow(TimeSpan configuredSustain, TimeSpan sampleInterval, int minSamples)
    {
        var needed = TimeSpan.FromTicks(sampleInterval.Ticks * Math.Max(1, minSamples));
        return configuredSustain >= needed ? configuredSustain : needed;
    }

    public static string BuildDedupeKeyPrefix(
        int serverId,
        string hourBucket,
        TrafficAlertScope scope,
        string? interfaceName)
    {
        if (scope == TrafficAlertScope.Server)
        {
            return $"traffic-thresh:{serverId}:{hourBucket}:server:";
        }

        string safeIface = SanitizeInterfaceToken(interfaceName);
        return $"traffic-thresh:{serverId}:{hourBucket}:iface:{safeIface}:";
    }

    public const int NotificationKeyMaxLength = 200;

    public static string BuildNotificationKey(
        string dedupePrefix,
        bool rxExceeded,
        bool txExceeded,
        string userId)
    {
        string direction = (rxExceeded ? "rx" : string.Empty) + (txExceeded ? "tx" : string.Empty);
        if (string.IsNullOrEmpty(direction))
        {
            direction = "any";
        }

        string uid = string.IsNullOrWhiteSpace(userId) ? "_" : userId.Trim();
        string key = $"{dedupePrefix}{direction}:{uid}";
        if (key.Length <= NotificationKeyMaxLength)
        {
            return key;
        }

        // Prefer a stable hash of the user id over truncating (truncation can collide).
        string uidToken = StableHex(uid, 8);
        key = $"{dedupePrefix}{direction}:{uidToken}";
        return key.Length <= NotificationKeyMaxLength
            ? key
            : Clip(key, NotificationKeyMaxLength);
    }

    /// <summary>
    /// Keeps interface tokens short enough that
    /// <c>traffic-thresh:{server}:{hour}:iface:{token}:{rx|tx}:{userId}</c>
    /// stays within <see cref="Models.UserNotification.Key"/> max length (200).
    /// </summary>
    public const int MaxInterfaceTokenLength = 48;

    public static string SanitizeInterfaceToken(string? interfaceName)
    {
        if (string.IsNullOrWhiteSpace(interfaceName))
        {
            return "_";
        }

        // Notification keys use ':' as a delimiter — neutralize it in interface names.
        string cleaned = interfaceName.Trim()
            .Replace(':', '_')
            .Replace('/', '_');

        if (cleaned.Length <= MaxInterfaceTokenLength)
        {
            return cleaned;
        }

        // Preserve a readable prefix + stable suffix so long names still dedupe correctly.
        string suffix = StableHex(cleaned.ToLowerInvariant(), 8);
        int keep = MaxInterfaceTokenLength - 1 - suffix.Length;
        if (keep < 8)
        {
            return suffix;
        }

        return cleaned[..keep] + "_" + suffix;
    }

    public static string Clip(string value, int maxLength)
    {
        if (string.IsNullOrEmpty(value) || value.Length <= maxLength)
        {
            return value;
        }

        return value[..Math.Max(0, maxLength)];
    }

    private static string StableHex(string value, int hexChars)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(value));
        var sb = new StringBuilder(hexChars);
        for (int i = 0; i < hash.Length && sb.Length < hexChars; i++)
        {
            sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
        }

        return sb.ToString(0, Math.Min(hexChars, sb.Length));
    }
}
