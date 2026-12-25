namespace RadaTik.Domain.CollectionPoint;

/// <summary>احتساب أشهر التأخر في الاشتراك (منطق نقي).</summary>
public static class SubscriptionArrearsCalculator
{
    /// <summary>أسماء الأشهر بالصيغة الشامية (كانون الثاني … كانون الأول).</summary>
    private static readonly string[] LevantineMonthNames =
    [
        "",
        "كانون الثاني",
        "شباط",
        "آذار",
        "نيسان",
        "أيار",
        "حزيران",
        "تموز",
        "آب",
        "أيلول",
        "تشرين الأول",
        "تشرين الثاني",
        "كانون الأول"
    ];

    /// <summary>
    /// عدد دورات الشهر المستحقة حتى يصبح تاريخ الانتهاء ≥ الآن.
    /// يُحسب بإضافة أشهر كاملة على وقت الانتهاء الفعلي (وليس تاريخ اليوم فقط)،
    /// حتى لا يبقى الاشتراك منتهياً بعد التسديد بسبب فرق الساعة.
    /// </summary>
    public static int CalculatePendingMonths(DateTime? accountExpirationDate, DateTime now)
    {
        if (!accountExpirationDate.HasValue || accountExpirationDate.Value >= now)
        {
            return 1;
        }

        int months = 0;
        DateTime cursor = accountExpirationDate.Value;
        // سقف أمان: 120 شهراً يمنع حلقة لا نهائية على بيانات تالفة.
        while (cursor < now && months < 120)
        {
            cursor = cursor.AddMonths(1);
            months++;
        }

        return Math.Max(1, months);
    }

    /// <summary>
    /// أسماء الأشهر المستحقة للتجديد بالصيغة الشامية (بدل الرقم فقط).
    /// عند التأخر: من شهر الانتهاء بعدد أشهر التأخر.
    /// إن لم ينتهِ الاشتراك: شهر التجديد الحالي (شهر واحد).
    /// </summary>
    public static IReadOnlyList<string> GetUnrenewedMonthNames(DateTime? accountExpirationDate, DateTime now)
    {
        int count = CalculatePendingMonths(accountExpirationDate, now);
        DateTime cursor = accountExpirationDate.HasValue && accountExpirationDate.Value < now
            ? new DateTime(accountExpirationDate.Value.Year, accountExpirationDate.Value.Month, 1)
            : new DateTime(now.Year, now.Month, 1);

        List<string> names = new(count);
        for (int i = 0; i < count; i++)
        {
            names.Add(LevantineMonthName(cursor.Month));
            cursor = cursor.AddMonths(1);
        }

        return names;
    }

    public static string LevantineMonthName(int month)
    {
        if (month is < 1 or > 12)
        {
            return "—";
        }

        return LevantineMonthNames[month];
    }
}
