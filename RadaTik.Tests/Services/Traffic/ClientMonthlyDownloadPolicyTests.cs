using RadaTik.Helpers;
using RadaTik.Services.Traffic;
using Xunit;

namespace RadaTik.Tests.Services.Traffic;

public sealed class ClientMonthlyDownloadPolicyTests
{
    [Fact]
    public void GetMonthKey_UsesDamascusCalendar()
    {
        DateTime utc = new(2026, 11, 12, 8, 0, 0, DateTimeKind.Utc);
        Assert.Equal("2026-11", ClientMonthlyDownloadPolicy.GetMonthKey(utc));
    }

    [Fact]
    public void GetNextMonthResetUtc_IsFirstOfNextMonthDamascus()
    {
        DateTime utc = new(2026, 11, 12, 8, 0, 0, DateTimeKind.Utc);
        DateTime resetUtc = ClientMonthlyDownloadPolicy.GetNextMonthResetUtc(utc);
        DateTime local = TimeZoneInfo.ConvertTimeFromUtc(resetUtc, AppClock.Zone);
        Assert.Equal(new DateTime(2026, 12, 1), local.Date);
        Assert.Equal(TimeSpan.Zero, local.TimeOfDay);
    }

    [Fact]
    public void ComputeDeltaBytes_FirstSample_IsZero()
    {
        Assert.Equal(0, ClientMonthlyDownloadPolicy.ComputeDeltaBytes(null, 1000));
    }

    [Fact]
    public void ComputeDeltaBytes_IncreasesForward()
    {
        Assert.Equal(500, ClientMonthlyDownloadPolicy.ComputeDeltaBytes(1000, 1500));
    }

    [Fact]
    public void ComputeDeltaBytes_CounterReset_UsesCurrentAsFresh()
    {
        Assert.Equal(40, ClientMonthlyDownloadPolicy.ComputeDeltaBytes(9000, 40));
    }

    [Theory]
    [InlineData("10510/159690614", 10510, 159690614)]
    [InlineData("10510,159690614", 10510, 159690614)]
    [InlineData("", 0, 0)]
    public void TryParseSlashPair_ParsesRouterOsBytes(string raw, long first, long second)
    {
        bool ok = ClientMonthlyDownloadPolicy.TryParseSlashPair(raw, out long a, out long b);
        if (string.IsNullOrWhiteSpace(raw))
        {
            Assert.False(ok);
            return;
        }

        Assert.True(ok);
        Assert.Equal(first, a);
        Assert.Equal(second, b);
    }

    [Fact]
    public void EstimateNeededMbps_ScalesWithMonthlyVolume()
    {
        long fortyGb = 40L * 1024 * 1024 * 1024;
        Assert.Equal(16m, ClientMonthlyDownloadPolicy.EstimateNeededMbps(fortyGb, 30));

        long fiveHundredGb = 500L * 1024 * 1024 * 1024;
        Assert.Equal(100m, ClientMonthlyDownloadPolicy.EstimateNeededMbps(fiveHundredGb, 30));
    }
}
