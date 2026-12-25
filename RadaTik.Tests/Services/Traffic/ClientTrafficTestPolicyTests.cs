using RadaTik.Helpers;
using RadaTik.Services.Traffic;
using Xunit;

namespace RadaTik.Tests.Services.Traffic;

public sealed class ClientTrafficTestPolicyTests
{
    [Fact]
    public void ResolveChargeAmount_FirstOfDay_IsFree()
    {
        Assert.Equal(0m, ClientTrafficTestPolicy.ResolveChargeAmount(hadTestToday: false, paidAmount: 50m));
    }

    [Fact]
    public void ResolveChargeAmount_AfterFirst_UsesPaidAmount()
    {
        Assert.Equal(50m, ClientTrafficTestPolicy.ResolveChargeAmount(hadTestToday: true, paidAmount: 50m));
    }

    [Fact]
    public void GetNextEligibleUtc_AddsCooldownMinutes()
    {
        DateTime started = new(2026, 11, 8, 10, 0, 0, DateTimeKind.Utc);
        DateTime next = ClientTrafficTestPolicy.GetNextEligibleUtc(started, cooldownMinutes: 60);
        Assert.Equal(started.AddMinutes(60), next);
    }

    [Fact]
    public void GetDamascusDayStartUtc_ReturnsLocalMidnightAsUtc()
    {
        DateTime utcNow = new(2026, 11, 8, 12, 30, 0, DateTimeKind.Utc);
        DateTime dayStartUtc = ClientTrafficTestPolicy.GetDamascusDayStartUtc(utcNow);

        DateTime local = TimeZoneInfo.ConvertTimeFromUtc(dayStartUtc, AppClock.Zone);
        Assert.Equal(TimeSpan.Zero, local.TimeOfDay);
        Assert.Equal(new DateTime(2026, 11, 8), local.Date);
    }
}
