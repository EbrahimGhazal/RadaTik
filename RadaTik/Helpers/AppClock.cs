namespace RadaTik.Helpers;

/// <summary>
/// ساعة العمل في النظام بالكامل: توقيت دمشق (Asia/Damascus)،
/// بغض النظر عن منطقة زمن الخادم أو الحاوية.
/// استخدم <see cref="Now"/> بدل <see cref="DateTime.Now"/> في منطق الأعمال والعرض والجدولة.
/// </summary>
public static class AppClock
{
    public const string TimeZoneId = "Asia/Damascus";

    public static TimeZoneInfo Zone { get; } = ResolveDamascusZone();

    /// <summary>الوقت الحالي بتوقيت دمشق (بدون Kind=Local الخاص بالخادم).</summary>
    public static DateTime Now =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Zone);

    public static DateTime Today => Now.Date;

    public static DateTime UtcNow => DateTime.UtcNow;

    /// <summary>تحويل قيمة مخزّنة (UTC أو غير محددة) إلى توقيت دمشق للعرض.</summary>
    public static DateTime ToDamascus(DateTime value)
    {
        if (value.Kind == DateTimeKind.Utc)
        {
            return TimeZoneInfo.ConvertTimeFromUtc(value, Zone);
        }

        if (value.Kind == DateTimeKind.Local)
        {
            return TimeZoneInfo.ConvertTime(value, TimeZoneInfo.Local, Zone);
        }

        // Unspecified: نفترض أنها مخزّنة أصلاً بتوقيت دمشق/العمل.
        return value;
    }

    public static string Format(DateTime value, string format = "yyyy/MM/dd HH:mm") =>
        ToDamascus(value).ToString(format);

    private static TimeZoneInfo ResolveDamascusZone()
    {
        foreach (string id in new[] { TimeZoneId, "Syria Standard Time" })
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (TimeZoneNotFoundException)
            {
            }
            catch (InvalidTimeZoneException)
            {
            }
        }

        return TimeZoneInfo.CreateCustomTimeZone(
            TimeZoneId,
            TimeSpan.FromHours(3),
            "Damascus",
            "Damascus");
    }
}

/// <summary>امتدادات عرض الوقت بتوقيت دمشق بدل <c>ToLocalTime()</c> الخاص بالخادم.</summary>
public static class AppClockExtensions
{
    public static DateTime ToDamascusTime(this DateTime value) => AppClock.ToDamascus(value);

    public static DateTime? ToDamascusTime(this DateTime? value) =>
        value.HasValue ? AppClock.ToDamascus(value.Value) : null;

    public static DateTime ToDamascusTime(this DateTimeOffset value) =>
        TimeZoneInfo.ConvertTime(value, AppClock.Zone).DateTime;

    public static DateTime? ToDamascusTime(this DateTimeOffset? value) =>
        value.HasValue ? value.Value.ToDamascusTime() : null;
}
