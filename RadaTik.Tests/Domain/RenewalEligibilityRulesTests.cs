using RadaTik.Domain.Clients;
using RadaTik.Domain.Common;
using Xunit;

namespace RadaTik.Tests.Domain;

public sealed class RenewalEligibilityRulesTests
{
    [Theory]
    [InlineData(true, 100, 50, true)]
    [InlineData(true, 40, 50, false)]
    [InlineData(false, 100, 50, false)]
    [InlineData(true, 100, 0, false)]
    public void CanRenewFromWallet_RequiresInvoicesBalanceAndPositiveDue(
        bool invoicesOk,
        decimal balance,
        decimal due,
        bool expected)
    {
        Assert.Equal(
            expected,
            RenewalEligibilityRules.CanRenewFromWallet(invoicesOk, balance, due));
    }

    [Fact]
    public void EnsureNoBlockingInvoices_WhenBlocked_FailsWithCounts()
    {
        ServiceResult result = RenewalEligibilityRules.EnsureNoBlockingInvoices(
            canRenew: false,
            pendingInvoicesCount: 2,
            totalOutstanding: 1500m);

        Assert.False(result.IsSuccess);
        Assert.Contains("2", result.ErrorMessage);
        Assert.Contains("1,500", result.ErrorMessage);
    }

    [Fact]
    public void EnsureNoBlockingInvoices_WhenClear_Succeeds()
    {
        Assert.True(
            RenewalEligibilityRules.EnsureNoBlockingInvoices(true, 0, 0m).IsSuccess);
    }
}
