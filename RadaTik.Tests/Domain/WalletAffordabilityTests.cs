using RadaTik.Domain.Common;
using RadaTik.Domain.Funding;
using Xunit;

namespace RadaTik.Tests.Domain;

public sealed class WalletAffordabilityTests
{
    [Theory]
    [InlineData(100, 50, true)]
    [InlineData(50, 50, true)]
    [InlineData(49.99, 50, false)]
    [InlineData(0, 0, true)]
    [InlineData(10, 0, true)]
    public void CanAfford_MatchesBalanceAgainstRequired(decimal balance, decimal required, bool expected)
    {
        Assert.Equal(expected, WalletAffordability.CanAfford(balance, required));
    }

    [Fact]
    public void EnsureCanAfford_WhenShort_UsesCustomMessage()
    {
        ServiceResult result = WalletAffordability.EnsureCanAfford(10m, 20m, "رصيد غير كافٍ للاختبار");
        Assert.False(result.IsSuccess);
        Assert.Equal("رصيد غير كافٍ للاختبار", result.ErrorMessage);
    }

    [Fact]
    public void EnsureCanAfford_WhenEnough_Succeeds()
    {
        Assert.True(WalletAffordability.EnsureCanAfford(100m, 40m).IsSuccess);
    }
}
