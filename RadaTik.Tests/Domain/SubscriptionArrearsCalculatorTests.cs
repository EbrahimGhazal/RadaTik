using RadaTik.Domain.CollectionPoint;
using Xunit;

namespace RadaTik.Tests.Domain;

public sealed class SubscriptionArrearsCalculatorTests
{
    [Fact]
    public void CalculatePendingMonths_WhenNotExpired_ReturnsOne()
    {
        DateTime now = new(2026, 5, 15);
        DateTime expiration = new(2026, 6, 1);

        int months = SubscriptionArrearsCalculator.CalculatePendingMonths(expiration, now);

        Assert.Equal(1, months);
    }

    [Fact]
    public void CalculatePendingMonths_WhenExpired_ReturnsAtLeastOne()
    {
        DateTime now = new(2026, 5, 15);
        DateTime expiration = new(2026, 3, 10);

        int months = SubscriptionArrearsCalculator.CalculatePendingMonths(expiration, now);

        // 10 آذار → 10 نيسان → 10 أيار → 10 حزيران = 3 دورات حتى تجاوز 15 أيار
        Assert.Equal(3, months);
    }

    [Fact]
    public void CalculatePendingMonths_SameCalendarAnniversary_EarlierClock_StillOne()
    {
        // انتهاء 5 تشرين الثاني 15:00 — الدفع 5 كانون الأول 10:00: دورة واحدة كافية
        DateTime expiration = new(2026, 11, 5, 15, 0, 0);
        DateTime now = new(2026, 12, 5, 10, 0, 0);

        int months = SubscriptionArrearsCalculator.CalculatePendingMonths(expiration, now);

        Assert.Equal(1, months);
        Assert.True(expiration.AddMonths(months) >= now);
    }

    [Fact]
    public void CalculatePendingMonths_SameCalendarAnniversary_LaterClock_NeedsTwo()
    {
        // انتهاء 5 تشرين الثاني 08:00 — الدفع 5 كانون الأول 10:00: الدورة الأولى انتهت فعلاً
        DateTime expiration = new(2026, 11, 5, 8, 0, 0);
        DateTime now = new(2026, 12, 5, 10, 0, 0);

        int months = SubscriptionArrearsCalculator.CalculatePendingMonths(expiration, now);

        Assert.Equal(2, months);
        Assert.True(expiration.AddMonths(months) >= now);
    }

    [Fact]
    public void CalculatePendingMonths_ResultAlwaysKeepsServiceValid()
    {
        DateTime expiration = new(2026, 11, 5, 8, 0, 0);
        DateTime now = new(2026, 12, 10, 12, 0, 0);

        int months = SubscriptionArrearsCalculator.CalculatePendingMonths(expiration, now);

        Assert.True(expiration.AddMonths(months) >= now);
    }

    [Fact]
    public void GetUnrenewedMonthNames_WhenNotExpired_ReturnsCurrentLevantineMonth()
    {
        DateTime now = new(2026, 11, 7);
        DateTime expiration = new(2026, 12, 1);

        IReadOnlyList<string> names = SubscriptionArrearsCalculator.GetUnrenewedMonthNames(expiration, now);

        Assert.Single(names);
        Assert.Equal("تشرين الثاني", names[0]);
    }

    [Fact]
    public void GetUnrenewedMonthNames_WhenExpired_ReturnsLevantineNames()
    {
        DateTime now = new(2026, 11, 7);
        DateTime expiration = new(2026, 10, 1);

        IReadOnlyList<string> names = SubscriptionArrearsCalculator.GetUnrenewedMonthNames(expiration, now);

        Assert.NotEmpty(names);
        Assert.Equal("تشرين الأول", names[0]);
        Assert.Contains(names, n => n is "تشرين الأول" or "تشرين الثاني");
    }

    [Fact]
    public void GetUnrenewedMonthNames_NeverReturnsNumericOnly()
    {
        DateTime now = new(2026, 11, 7);
        DateTime expiration = new(2026, 11, 1);

        IReadOnlyList<string> names = SubscriptionArrearsCalculator.GetUnrenewedMonthNames(expiration, now);

        Assert.All(names, n => Assert.False(int.TryParse(n, out _)));
        Assert.Contains("تشرين الثاني", names);
    }
}
