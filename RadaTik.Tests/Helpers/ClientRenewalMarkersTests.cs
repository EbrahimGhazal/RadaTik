using RadaTik.Helpers;
using Xunit;

namespace RadaTik.Tests.Helpers;

public sealed class ClientRenewalMarkersTests
{
    [Fact]
    public void IsRenewedThisMonth_TrueOnlyForSameCalendarMonth()
    {
        DateTime now = new(2026, 12, 11, 12, 0, 0);
        Assert.True(ClientRenewalMarkers.IsRenewedThisMonth(new DateTime(2026, 12, 1), now));
        Assert.False(ClientRenewalMarkers.IsRenewedThisMonth(new DateTime(2026, 11, 30), now));
        Assert.False(ClientRenewalMarkers.IsRenewedThisMonth(null, now));
    }

    [Fact]
    public void IsWithinCourtesyAccessWindow_UsesMaxDaysFromLastCourtesy()
    {
        DateTime now = new(2026, 12, 11, 12, 0, 0);
        Assert.True(ClientRenewalMarkers.IsWithinCourtesyAccessWindow(now.AddDays(-2), now));
        Assert.False(ClientRenewalMarkers.IsWithinCourtesyAccessWindow(now.AddDays(-6), now));
        Assert.False(ClientRenewalMarkers.IsWithinCourtesyAccessWindow(null, now));
    }
}
