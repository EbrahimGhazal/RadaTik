using RadaTik.Helpers;
using Xunit;

namespace RadaTik.Tests.Helpers;

public sealed class ClientOfflineDurationTests
{
    [Fact]
    public void IsOfflineAtLeast_RequiresActiveDisconnectedAndKnownLastSeen()
    {
        DateTime now = new(2026, 10, 23, 12, 0, 0, DateTimeKind.Utc);
        DateTime twoDaysAgo = now.AddDays(-2);

        Assert.True(ClientOfflineDuration.IsOfflineAtLeast(true, false, twoDaysAgo, 1, now));
        Assert.True(ClientOfflineDuration.IsOfflineAtLeast(true, false, twoDaysAgo, 2, now));
        Assert.False(ClientOfflineDuration.IsOfflineAtLeast(true, false, twoDaysAgo, 3, now));
        Assert.False(ClientOfflineDuration.IsOfflineAtLeast(true, true, twoDaysAgo, 1, now));
        Assert.False(ClientOfflineDuration.IsOfflineAtLeast(false, false, twoDaysAgo, 1, now));
        Assert.False(ClientOfflineDuration.IsOfflineAtLeast(true, false, null, 1, now));
    }

    [Theory]
    [InlineData(30, "منذ 30 دقيقة")]
    [InlineData(90, "منذ ساعة")]
    [InlineData(1500, "منذ يوم")]
    [InlineData(3000, "منذ يومين")]
    [InlineData(7200, "منذ 5 أيام")]
    public void FormatArabicLabel_UsesReadableDurations(int minutesAgo, string expected)
    {
        DateTime now = new(2026, 10, 23, 12, 0, 0, DateTimeKind.Utc);
        string label = ClientOfflineDuration.FormatArabicLabel(
            isActive: true,
            isCurrentlyConnected: false,
            lastSeenOnlineUtc: now.AddMinutes(-minutesAgo),
            utcNow: now);

        Assert.Equal(expected, label);
    }

    [Fact]
    public void FormatArabicLabel_UnknownWhenNeverSeen()
    {
        Assert.Equal(
            "لم يُرصد بعد",
            ClientOfflineDuration.FormatArabicLabel(true, false, null));
    }

    [Fact]
    public void NeedsPersist_RespectsThrottleWindow()
    {
        DateTime now = DateTime.UtcNow;
        Assert.True(ClientOfflineDuration.NeedsPersist(null, now));
        Assert.True(ClientOfflineDuration.NeedsPersist(now.AddMinutes(-6), now));
        Assert.False(ClientOfflineDuration.NeedsPersist(now.AddMinutes(-2), now));
    }
}
