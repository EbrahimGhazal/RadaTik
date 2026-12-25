using RadaTik.Domain.Common;
using RadaTik.Domain.Dashboard;
using Xunit;

namespace RadaTik.Tests.Domain;

public sealed class NetworkDashboardMetricsRulesTests
{
    [Fact]
    public void EnsureNetworkSelected_WhenMissing_Fails()
    {
        ServiceResult result = NetworkDashboardMetricsRules.EnsureNetworkSelected(null);
        Assert.False(result.IsSuccess);
    }

    [Theory]
    [InlineData(10, 5, 100d)]
    [InlineData(5, 0, 0d)]
    [InlineData(8, 10, -20d)]
    public void ClientsChangePercent_ComputesRounded(int thisMonth, int lastMonth, double expected)
    {
        Assert.Equal(expected, NetworkDashboardMetricsRules.ClientsChangePercent(thisMonth, lastMonth));
    }

    [Fact]
    public void InactiveCount_NeverNegative()
    {
        Assert.Equal(0, NetworkDashboardMetricsRules.InactiveCount(3, 5));
        Assert.Equal(2, NetworkDashboardMetricsRules.InactiveCount(5, 3));
    }
}
