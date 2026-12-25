using RadaTik.Models.Business;

namespace RadaTik.Domain.CollectionPoint;

/// <summary>يوم وساعة انتهاء اشتراك موحّدان للشركة.</summary>
public readonly record struct UnifiedSubscriptionEnd(
    int DayOfMonth,
    int Hour = 23,
    int Minute = 59);

/// <summary>
/// حساب موحّد لأشهر التجديد وتاريخ الانتهاء الجديد حسب سياسة الشركة.
/// القاعدة: التمديد من <c>AccountExpirationDate</c> (إن وُجد)، وليس من «اليوم» بسبب الانتهاء.
/// عند تفعيل يوم/ساعة انتهاء موحّدين تُحاذى النتيجة للأمام دون تقصير المدة المحسوبة.
/// </summary>
public static class SubscriptionRenewalMath
{
    public static int ResolveBillableMonths(
        DateTime? accountExpirationDate,
        DateTime now,
        OverdueRenewalPolicy policy)
    {
        int pending = SubscriptionArrearsCalculator.CalculatePendingMonths(accountExpirationDate, now);
        return policy == OverdueRenewalPolicy.OneMonthOnly ? 1 : Math.Max(1, pending);
    }

    /// <summary>أساس التمديد: تاريخ الصلاحية الحالي دائماً عند وجوده.</summary>
    public static DateTime ResolveBaseDate(DateTime? accountExpirationDate, DateTime now) =>
        accountExpirationDate ?? now;

    public static DateTime ResolveNewExpiration(
        DateTime? accountExpirationDate,
        DateTime now,
        int months,
        OverdueRenewalPolicy policy,
        int? unifiedEndDay = null,
        int? unifiedEndHour = null,
        int? unifiedEndMinute = null)
    {
        UnifiedSubscriptionEnd? schedule = EffectiveUnifiedEnd(
            enabled: unifiedEndDay.HasValue,
            day: unifiedEndDay,
            hour: unifiedEndHour,
            minute: unifiedEndMinute);
        return ResolveNewExpiration(accountExpirationDate, now, months, policy, schedule);
    }

    public static DateTime ResolveNewExpiration(
        DateTime? accountExpirationDate,
        DateTime now,
        int months,
        OverdueRenewalPolicy policy,
        UnifiedSubscriptionEnd? unifiedEnd)
    {
        months = Math.Max(1, months);

        // أي شركة فعّلت يوم انتهاء موحّد: تجديد شهر واحد ينتهي على يوم تلك الشركة
        // من الشهر التالي للشهر الحالي (كل شركة حسب اليوم/الساعة التي اختارتها).
        if (unifiedEnd.HasValue && months == 1)
        {
            return ResolveNextMonthUnifiedEnd(now, unifiedEnd.Value);
        }

        DateTime baseDate = ResolveBaseDate(accountExpirationDate, now);
        DateTime candidate = baseDate.AddMonths(months);

        // شهر واحد فقط مع تأخر طويل: منح فترة خدمة فعّالة من الآن بدل تاريخ ما زال في الماضي.
        if (policy == OverdueRenewalPolicy.OneMonthOnly && candidate < now)
        {
            candidate = now.AddMonths(1);
        }

        // دفاع: بعد تسديد المتأخرات يجب ألا يبقى الانتهاء في الماضي (فرق الوقت/حدود الأيام).
        if (policy == OverdueRenewalPolicy.PayArrears)
        {
            while (candidate < now)
            {
                candidate = candidate.AddMonths(1);
            }
        }

        if (unifiedEnd.HasValue)
        {
            candidate = AlignToUnifiedEnd(candidate, unifiedEnd.Value);
        }

        return candidate;
    }

    /// <summary>
    /// أول لحظة انتهاء موحّدة بعد المرساة: يوم الشركة في نفس الشهر إن كان لاحقاً، وإلا الشهر التالي.
    /// </summary>
    public static DateTime FirstUnifiedEndStrictlyAfter(DateTime anchor, UnifiedSubscriptionEnd schedule)
    {
        DateTime thisMonth = WithDayAndTime(anchor, schedule);
        if (thisMonth > anchor)
        {
            return thisMonth;
        }

        return WithDayAndTime(anchor.AddMonths(1), schedule);
    }

    /// <summary>
    /// يضبط يوم/ساعة الانتهاء على جدول موحّد دون تقصير يوم كامل:
    /// إذا كان يوم التوحيد قبل يوم المرشّح يُنقل للشهر التالي.
    /// اختلاف الساعة فقط في نفس اليوم لا يقفز شهراً إضافياً (سبب شائع لـ«شهرين»).
    /// </summary>
    public static DateTime AlignToUnifiedEndDay(DateTime candidate, int dayOfMonth) =>
        AlignToUnifiedEnd(candidate, new UnifiedSubscriptionEnd(dayOfMonth));

    public static DateTime AlignToUnifiedEnd(DateTime candidate, UnifiedSubscriptionEnd schedule)
    {
        DateTime snapped = WithDayAndTime(candidate, schedule);
        if (snapped >= candidate)
        {
            return snapped;
        }

        // نفس اليوم وساعة التوحيد أبكر فقط → أبقِ يوم التوحيد دون قفزة شهر.
        if (snapped.Date == candidate.Date)
        {
            return snapped;
        }

        return WithDayAndTime(candidate.AddMonths(1), schedule);
    }

    /// <summary>تاريخ انتهاء للشهر التالي بيوم/ساعة موحّدين (بديل زر «حتى يوم 8»).</summary>
    public static DateTime ResolveNextMonthUnifiedEndDay(DateTime now, int dayOfMonth) =>
        ResolveNextMonthUnifiedEnd(now, new UnifiedSubscriptionEnd(dayOfMonth));

    public static DateTime ResolveNextMonthUnifiedEnd(DateTime now, UnifiedSubscriptionEnd schedule)
    {
        DateTime nextMonth = now.AddMonths(1);
        return WithDayAndTime(nextMonth, schedule);
    }

    /// <summary>
    /// تاريخ انتهاء افتراضي لمشترك جديد:
    /// مع التوحيد = يوم/وقت الشركة في الشهر التالي؛ بدون توحيد = الآن + شهر.
    /// </summary>
    public static DateTime ResolveDefaultNewClientExpiration(
        DateTime now,
        UnifiedSubscriptionEnd? unifiedEnd) =>
        unifiedEnd.HasValue
            ? ResolveNextMonthUnifiedEnd(now, unifiedEnd.Value)
            : now.AddMonths(1);

    /// <summary>
    /// يطبّق ساعة/دقيقة التوحيد على تاريخ معيّن (مفيد بعد حقول date التي تفقد الوقت).
    /// </summary>
    public static DateTime ApplyUnifiedEndTime(DateTime date, UnifiedSubscriptionEnd schedule) =>
        new(
            date.Year,
            date.Month,
            date.Day,
            Math.Clamp(schedule.Hour, 0, 23),
            Math.Clamp(schedule.Minute, 0, 59),
            0,
            0,
            date.Kind);

    public static bool TryNormalizeUnifiedEndDay(int? day, out int normalized)
    {
        if (day is >= 1 and <= 31)
        {
            normalized = day.Value;
            return true;
        }

        normalized = 0;
        return false;
    }

    public static int NormalizeUnifiedEndHour(int? hour) =>
        hour is >= 0 and <= 23 ? hour.Value : 23;

    public static int NormalizeUnifiedEndMinute(int? minute) =>
        minute is >= 0 and <= 59 ? minute.Value : 59;

    public static int? EffectiveUnifiedEndDay(bool enabled, int? day) =>
        enabled && TryNormalizeUnifiedEndDay(day, out int normalized) ? normalized : null;

    public static UnifiedSubscriptionEnd? EffectiveUnifiedEnd(
        bool enabled,
        int? day,
        int? hour = null,
        int? minute = null)
    {
        if (!enabled || !TryNormalizeUnifiedEndDay(day, out int normalizedDay))
        {
            return null;
        }

        return new UnifiedSubscriptionEnd(
            normalizedDay,
            NormalizeUnifiedEndHour(hour),
            NormalizeUnifiedEndMinute(minute));
    }

    private static DateTime WithDayAndTime(DateTime anchor, UnifiedSubscriptionEnd schedule)
    {
        int dim = DateTime.DaysInMonth(anchor.Year, anchor.Month);
        int day = Math.Min(Math.Clamp(schedule.DayOfMonth, 1, 31), dim);
        int hour = Math.Clamp(schedule.Hour, 0, 23);
        int minute = Math.Clamp(schedule.Minute, 0, 59);
        return new DateTime(
            anchor.Year,
            anchor.Month,
            day,
            hour,
            minute,
            0,
            0,
            anchor.Kind);
    }

    public static IReadOnlyList<string> ResolveBillableMonthNames(
        DateTime? accountExpirationDate,
        DateTime now,
        OverdueRenewalPolicy policy)
    {
        if (policy == OverdueRenewalPolicy.OneMonthOnly)
        {
            return [SubscriptionArrearsCalculator.LevantineMonthName(now.Month)];
        }

        return SubscriptionArrearsCalculator.GetUnrenewedMonthNames(accountExpirationDate, now);
    }
}
