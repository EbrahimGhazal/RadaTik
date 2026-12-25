using RadaTik.Helpers;
using Xunit;

namespace RadaTik.Tests.Helpers;

public sealed class CompanyWalletFundingSlaTests
{
    [Fact]
    public void IsOverdue_BeforeThreshold_False()
    {
        DateTime now = new(2026, 12, 5, 12, 0, 0);
        DateTime requested = now.AddMinutes(-29);
        Assert.False(CompanyWalletFundingSla.IsOverdue(requested, now));
    }

    [Fact]
    public void IsOverdue_AtOrAfterThreshold_True()
    {
        DateTime now = new(2026, 12, 5, 12, 0, 0);
        DateTime requested = now.AddMinutes(-30);
        Assert.True(CompanyWalletFundingSla.IsOverdue(requested, now));
    }

    [Fact]
    public void FormatWaitingAge_ShowsMinutes()
    {
        DateTime now = new(2026, 12, 5, 12, 0, 0);
        string label = CompanyWalletFundingSla.FormatWaitingAge(now.AddMinutes(-12), now);
        Assert.Contains("12", label);
    }
}
