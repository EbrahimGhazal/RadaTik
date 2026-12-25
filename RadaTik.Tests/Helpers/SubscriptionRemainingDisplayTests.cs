using RadaTik.Helpers;
using Xunit;

namespace RadaTik.Tests.Helpers;

public sealed class SubscriptionRemainingDisplayTests
{
    [Fact]
    public void FromExpiration_Null_ReturnsNull()
    {
        Assert.Null(SubscriptionRemainingDisplay.FromExpiration(null));
    }

    [Fact]
    public void FromExpiration_MoreThanOneDay_ShowsDays()
    {
        DateTime now = new(2026, 10, 8, 14, 30, 0);
        var result = SubscriptionRemainingDisplay.FromExpiration(new DateTime(2026, 10, 12), now);

        Assert.NotNull(result);
        Assert.Equal("04", result!.Text);
        Assert.Equal("success", result.Tone);
        Assert.False(result.UsesClockPrecision);
    }

    [Fact]
    public void FromExpiration_LastCalendarDay_ShowsHoursAndMinutes()
    {
        DateTime now = new(2026, 10, 10, 14, 30, 0);
        // تاريخ بدون وقت → حتى نهاية اليوم
        var result = SubscriptionRemainingDisplay.FromExpiration(new DateTime(2026, 10, 10), now);

        Assert.NotNull(result);
        Assert.True(result!.UsesClockPrecision);
        Assert.Equal("warning", result.Tone);
        Assert.Equal(0, result.CalendarDays);
        Assert.Equal("9س 29د", result.Text);
        Assert.Contains("23:59", result.Title);
    }

    [Fact]
    public void FromExpiration_LastHour_ShowsMinutesOnly()
    {
        DateTime now = new(2026, 10, 10, 23, 40, 0);
        var result = SubscriptionRemainingDisplay.FromExpiration(new DateTime(2026, 10, 10), now);

        Assert.NotNull(result);
        Assert.Equal("19د", result!.Text);
        Assert.True(result.UsesClockPrecision);
    }

    [Fact]
    public void FromExpiration_UsesCompanyCutoff_NotStoredClockTime()
    {
        DateTime now = new(2026, 10, 10, 10, 0, 0);
        var result = SubscriptionRemainingDisplay.FromExpiration(
            new DateTime(2026, 10, 10, 12, 15, 0),
            now,
            cutoffMinutes: 8 * 60);

        Assert.NotNull(result);
        Assert.Equal("00", result!.Text);
        Assert.Equal("danger", result.Tone);
        Assert.False(result.UsesClockPrecision);
    }

    [Fact]
    public void FromExpiration_AtSevenPm_CutoffEightPm_ShowsAboutOneHour()
    {
        DateTime now = new(2026, 10, 8, 19, 0, 0);
        var result = SubscriptionRemainingDisplay.FromExpiration(
            new DateTime(2026, 10, 8),
            now,
            cutoffMinutes: 20 * 60);

        Assert.NotNull(result);
        Assert.Equal("1س 00د", result!.Text);
        Assert.Contains("20:00", result.Title);
    }

    [Fact]
    public void FromExpiration_Within24HoursBeforeMorningCutoff_ShowsClock()
    {
        DateTime now = new(2026, 10, 10, 20, 0, 0);
        var result = SubscriptionRemainingDisplay.FromExpiration(
            new DateTime(2026, 10, 11),
            now,
            cutoffMinutes: 8 * 60);

        Assert.NotNull(result);
        Assert.True(result!.UsesClockPrecision);
        Assert.Equal("12س 00د", result.Text);
    }

    [Fact]
    public void FromExpiration_Past_ShowsNegativeDays()
    {
        DateTime now = new(2026, 10, 12, 10, 0, 0);
        var result = SubscriptionRemainingDisplay.FromExpiration(new DateTime(2026, 10, 10), now);

        Assert.NotNull(result);
        Assert.Equal("-02", result!.Text);
        Assert.Equal("danger", result.Tone);
        Assert.False(result.UsesClockPrecision);
    }
}
