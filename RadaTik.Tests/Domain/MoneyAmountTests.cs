using RadaTik.Domain.ValueObjects;
using RadaTik.Models;
using Xunit;

namespace RadaTik.Tests.Domain;

public sealed class MoneyAmountTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(0.009)]
    public void TryCreate_NonPositive_Fails(decimal amount)
    {
        var result = MoneyAmount.TryCreate(amount, PricingCurrency.SYP_New);
        Assert.False(result.IsSuccess);
        Assert.Contains("أكبر من صفر", result.ErrorMessage);
    }

    [Fact]
    public void TryCreate_Positive_Succeeds()
    {
        var result = MoneyAmount.TryCreate(25.5m, PricingCurrency.USD);
        Assert.True(result.IsSuccess);
        Assert.Equal(25.5m, result.Value.Amount);
        Assert.Equal(PricingCurrency.USD, result.Value.Currency);
    }
}
