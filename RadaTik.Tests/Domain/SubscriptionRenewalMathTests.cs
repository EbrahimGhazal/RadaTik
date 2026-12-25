using RadaTik.Domain.CollectionPoint;
using RadaTik.Models.Business;
using Xunit;

namespace RadaTik.Tests.Domain;

public sealed class SubscriptionRenewalMathTests
{
    [Fact]
    public void ResolveBillableMonths_OneMonthOnly_AlwaysOne()
    {
        DateTime now = new(2026, 11, 26);
        DateTime expired = new(2026, 8, 1);

        int months = SubscriptionRenewalMath.ResolveBillableMonths(
            expired,
            now,
            OverdueRenewalPolicy.OneMonthOnly);

        Assert.Equal(1, months);
    }

    [Fact]
    public void ResolveBillableMonths_PayArrears_UsesPending()
    {
        DateTime now = new(2026, 11, 26);
        DateTime expired = new(2026, 8, 1);

        int months = SubscriptionRenewalMath.ResolveBillableMonths(
            expired,
            now,
            OverdueRenewalPolicy.PayArrears);

        Assert.True(months >= 3);
    }

    [Fact]
    public void ResolveNewExpiration_AlwaysFromExpirationWhenPresent()
    {
        DateTime now = new(2026, 11, 26);
        DateTime expiration = new(2026, 12, 10);

        DateTime next = SubscriptionRenewalMath.ResolveNewExpiration(
            expiration,
            now,
            months: 1,
            OverdueRenewalPolicy.PayArrears);

        Assert.Equal(new DateTime(2027, 1, 10), next);
    }

    [Fact]
    public void ResolveNewExpiration_PayArrears_FromExpiredDate()
    {
        DateTime now = new(2026, 11, 26);
        DateTime expired = new(2026, 8, 10);

        DateTime next = SubscriptionRenewalMath.ResolveNewExpiration(
            expired,
            now,
            months: 3,
            OverdueRenewalPolicy.PayArrears);

        // 10 آب + 3 = 10 تشرين الثاني (ما زال قبل الآن) → يُدفع لدورة إضافية حتى يصبح صالحاً
        Assert.Equal(new DateTime(2026, 12, 10), next);
        Assert.True(next >= now);
    }

    [Fact]
    public void ResolveNewExpiration_PayArrears_NeverLeavesPastExpiration()
    {
        DateTime now = new(2026, 12, 5, 10, 0, 0);
        DateTime expired = new(2026, 11, 5, 8, 0, 0);

        int months = SubscriptionRenewalMath.ResolveBillableMonths(
            expired,
            now,
            OverdueRenewalPolicy.PayArrears);
        DateTime next = SubscriptionRenewalMath.ResolveNewExpiration(
            expired,
            now,
            months,
            OverdueRenewalPolicy.PayArrears);

        Assert.True(next >= now);
    }

    [Fact]
    public void ResolveNewExpiration_OneMonthOnly_FloorsWhenStillPast()
    {
        DateTime now = new(2026, 11, 26, 12, 0, 0);
        DateTime expired = new(2026, 8, 10);

        DateTime next = SubscriptionRenewalMath.ResolveNewExpiration(
            expired,
            now,
            months: 1,
            OverdueRenewalPolicy.OneMonthOnly);

        Assert.Equal(now.AddMonths(1), next);
    }

    [Fact]
    public void ResolveNewExpiration_UnifiedDay_OneMonth_UsesNextCalendarMonthCompanyDay()
    {
        DateTime now = new(2026, 3, 10);
        DateTime expiration = new(2026, 3, 20);

        DateTime next = SubscriptionRenewalMath.ResolveNewExpiration(
            expiration,
            now,
            months: 1,
            OverdueRenewalPolicy.PayArrears,
            unifiedEndDay: 6);

        Assert.Equal(new DateTime(2026, 4, 6), next.Date);
    }

    [Fact]
    public void AlignToUnifiedEndDay_SameOrLaterDay_KeepsMonth()
    {
        DateTime candidate = new(2026, 4, 3);
        DateTime aligned = SubscriptionRenewalMath.AlignToUnifiedEndDay(candidate, 6);
        Assert.Equal(new DateTime(2026, 4, 6), aligned.Date);
    }

    [Fact]
    public void AlignToUnifiedEndDay_ShortMonth_ClampsToLastDay()
    {
        DateTime candidate = new(2026, 2, 10);
        DateTime aligned = SubscriptionRenewalMath.AlignToUnifiedEndDay(candidate, 31);
        Assert.Equal(new DateTime(2026, 2, 28), aligned.Date);
    }

    [Fact]
    public void ResolveNextMonthUnifiedEndDay_UsesRequestedDay()
    {
        DateTime now = new(2026, 3, 28);
        DateTime next = SubscriptionRenewalMath.ResolveNextMonthUnifiedEndDay(now, 6);
        Assert.Equal(new DateTime(2026, 4, 6), next.Date);
    }

    [Fact]
    public void AlignToUnifiedEnd_AppliesHourAndMinute()
    {
        DateTime candidate = new(2026, 4, 3, 8, 0, 0);
        DateTime aligned = SubscriptionRenewalMath.AlignToUnifiedEnd(
            candidate,
            new UnifiedSubscriptionEnd(6, 23, 59));

        Assert.Equal(new DateTime(2026, 4, 6, 23, 59, 0), aligned);
    }

    [Fact]
    public void AlignToUnifiedEnd_SameDayEarlierHour_KeepsSameDay()
    {
        // المرشّح 6 نيسان 18:00 — الهدف 6 نيسان 10:00 (نفس اليوم) لا يقفز لشهر إضافي
        DateTime candidate = new(2026, 4, 6, 18, 0, 0);
        DateTime aligned = SubscriptionRenewalMath.AlignToUnifiedEnd(
            candidate,
            new UnifiedSubscriptionEnd(6, 10, 0));

        Assert.Equal(new DateTime(2026, 4, 6, 10, 0, 0), aligned);
    }

    [Fact]
    public void ResolveNewExpiration_OneMonthOnly_Unified_DoesNotJumpTwoMonths()
    {
        // شركة يوم 7 @ 05:59 — تجديد متأخر في 11 كانون الأول يجب أن ينتهي 7 كانون الثاني وليس 7 شباط
        DateTime now = new(2026, 12, 11, 21, 24, 0);
        DateTime expired = new(2026, 12, 7, 5, 59, 0);

        DateTime next = SubscriptionRenewalMath.ResolveNewExpiration(
            expired,
            now,
            months: 1,
            OverdueRenewalPolicy.OneMonthOnly,
            new UnifiedSubscriptionEnd(7, 5, 59));

        Assert.Equal(new DateTime(2027, 1, 7, 5, 59, 0), next);
    }

    [Fact]
    public void ResolveNewExpiration_OneMonthOnly_Unified_AfterCutoffDay_EndsNextCompanyDay()
    {
        // انتهاء سابق يوم 10 — كان يُنتج 7 شباط (57 يوماً من 12 كانون الأول)
        DateTime now = new(2026, 12, 12, 17, 43, 0);
        DateTime previous = new(2026, 12, 10, 23, 59, 0);

        DateTime next = SubscriptionRenewalMath.ResolveNewExpiration(
            previous,
            now,
            months: 1,
            OverdueRenewalPolicy.OneMonthOnly,
            new UnifiedSubscriptionEnd(7, 5, 59));

        Assert.Equal(new DateTime(2027, 1, 7, 5, 59, 0), next);
        Assert.True((next.Date - now.Date).TotalDays < 40);
    }

    [Fact]
    public void ResolveNewExpiration_OneMonthOnly_Unified_AlwaysNextCalendarMonthDay()
    {
        // بغض النظر عن تاريخ الانتهاء السابق: كانون الأول → 7 كانون الثاني
        DateTime now = new(2026, 12, 12, 10, 0, 0);
        DateTime currentEnd = new(2027, 1, 7, 5, 59, 0);

        DateTime next = SubscriptionRenewalMath.ResolveNewExpiration(
            currentEnd,
            now,
            months: 1,
            OverdueRenewalPolicy.OneMonthOnly,
            new UnifiedSubscriptionEnd(7, 5, 59));

        Assert.Equal(new DateTime(2027, 1, 7, 5, 59, 0), next);
    }

    [Fact]
    public void ResolveNewExpiration_OneMonthOnly_Unified_JanuaryGoesToFebruary7()
    {
        DateTime now = new(2027, 1, 15, 9, 0, 0);

        DateTime next = SubscriptionRenewalMath.ResolveNewExpiration(
            null,
            now,
            months: 1,
            OverdueRenewalPolicy.OneMonthOnly,
            new UnifiedSubscriptionEnd(7, 5, 59));

        Assert.Equal(new DateTime(2027, 2, 7, 5, 59, 0), next);
    }

    [Fact]
    public void ResolveNewExpiration_Unified_UsesEachCompanyChosenDay()
    {
        DateTime now = new(2026, 12, 12, 18, 0, 0);

        DateTime companyA = SubscriptionRenewalMath.ResolveNewExpiration(
            null, now, 1, OverdueRenewalPolicy.OneMonthOnly,
            new UnifiedSubscriptionEnd(7, 5, 59));
        DateTime companyB = SubscriptionRenewalMath.ResolveNewExpiration(
            null, now, 1, OverdueRenewalPolicy.PayArrears,
            new UnifiedSubscriptionEnd(15, 23, 30));

        Assert.Equal(new DateTime(2027, 1, 7, 5, 59, 0), companyA);
        Assert.Equal(new DateTime(2027, 1, 15, 23, 30, 0), companyB);
    }

    [Fact]
    public void ResolveNewExpiration_UnifiedSchedule_IncludesTime()
    {
        DateTime now = new(2026, 3, 10);
        DateTime expiration = new(2026, 3, 1, 12, 0, 0);

        DateTime next = SubscriptionRenewalMath.ResolveNewExpiration(
            expiration,
            now,
            months: 1,
            OverdueRenewalPolicy.PayArrears,
            new UnifiedSubscriptionEnd(6, 22, 30));

        // آذار → يوم 6 من نيسان (الشهر التالي للشهر الحالي)
        Assert.Equal(new DateTime(2026, 4, 6, 22, 30, 0), next);
    }

    [Fact]
    public void ResolveDefaultNewClientExpiration_Unified_UsesNextMonthSchedule()
    {
        DateTime now = new(2026, 3, 28, 9, 15, 0);
        DateTime next = SubscriptionRenewalMath.ResolveDefaultNewClientExpiration(
            now,
            new UnifiedSubscriptionEnd(6, 23, 59));

        Assert.Equal(new DateTime(2026, 4, 6, 23, 59, 0), next);
    }

    [Fact]
    public void ResolveDefaultNewClientExpiration_Disabled_AddsOneMonth()
    {
        DateTime now = new(2026, 3, 10, 12, 0, 0);
        DateTime next = SubscriptionRenewalMath.ResolveDefaultNewClientExpiration(now, null);
        Assert.Equal(now.AddMonths(1), next);
    }
}
