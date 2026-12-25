using RadaTik.Helpers;
using RadaTik.Models;

namespace RadaTik.Services.CustomerService;

public enum AiDutySlotKind : byte
{
    Work = 0,
    Rest = 1,
    Meal = 2,
    Training = 3,
    OffHours = 4
}

public sealed class AiDutySlot
{
    public AiDutySlotKind Kind { get; init; }
    public string TitleArabic { get; init; } = string.Empty;
    public DateTime StartLocal { get; init; }
    public DateTime EndLocal { get; init; }
    public int DurationMinutes => Math.Max(0, (int)(EndLocal - StartLocal).TotalMinutes);
}

public sealed class AiDutyDayRoster
{
    public DateTime DayLocal { get; init; }
    public int BusinessStartHour { get; init; }
    public int BusinessEndHour { get; init; }
    public IReadOnlyList<AiDutySlot> Slots { get; init; } = [];
    public int WorkMinutes { get; init; }
    public int RestMinutes { get; init; }
    public int MealMinutes { get; init; }
    public int TrainingMinutes { get; init; }
}

/// <summary>يبني جدول يوم تنظيمي لموظفي AI من ساعات الدوام — بلا إيقاف الردود.</summary>
public static class CustomerServiceAiDutyRoster
{
    public static AiDutyDayRoster Build(int startHour, int endHour, DateTime? dayLocal = null)
    {
        DateTime day = (dayLocal ?? AppClock.Now).Date;
        int start = Math.Clamp(startHour, 0, 23);
        int end = Math.Clamp(endHour, 0, 23);
        if (start == end)
        {
            end = (start + 8) % 24;
            if (end <= start)
            {
                start = 9;
                end = 17;
            }
        }

        // لليوم الواحد فقط (بدون عبور منتصف الليل في الجدول التنظيمي)
        if (end <= start)
        {
            end = Math.Min(23, start + 8);
            if (end <= start)
            {
                start = 9;
                end = 17;
            }
        }

        DateTime cursor = day.AddHours(start);
        DateTime dayEnd = day.AddHours(end);
        int total = (int)(dayEnd - cursor).TotalMinutes;

        // كتل ثابتة: فطور30 + تدريب60 + غداء45 + استراحة60 + تدريب60 + تدريب60 + عشاء30 = 345
        const int fixedBlocks = 30 + 60 + 45 + 60 + 60 + 60 + 30;
        int workPool = Math.Max(0, total - fixedBlocks);
        int work1 = workPool / 2;
        int work2 = workPool - work1;

        // إن كان اليوم قصيراً جداً: قلّص التدريب إلى الحد الأدنى الممكن مع الإبقاء على الاستراحة ووجبة واحدة
        var slots = new List<AiDutySlot>();
        void Add(AiDutySlotKind kind, string title, int minutes)
        {
            if (minutes <= 0 || cursor >= dayEnd)
            {
                return;
            }

            DateTime endAt = cursor.AddMinutes(minutes);
            if (endAt > dayEnd)
            {
                endAt = dayEnd;
            }

            if (endAt <= cursor)
            {
                return;
            }

            slots.Add(new AiDutySlot
            {
                Kind = kind,
                TitleArabic = title,
                StartLocal = cursor,
                EndLocal = endAt
            });
            cursor = endAt;
        }

        if (total < 180)
        {
            // يوم قصير: وجبة + استراحة + تدريب مختصر + عمل
            Add(AiDutySlotKind.Meal, "وجبة", 20);
            Add(AiDutySlotKind.Training, "تدريب سريع — تطوير ذاتي", 30);
            Add(AiDutySlotKind.Work, "عمل", Math.Max(30, (int)(dayEnd - cursor).TotalMinutes / 2));
            Add(AiDutySlotKind.Rest, "استراحة", 30);
            Add(AiDutySlotKind.Training, "تدريب — تطوير الشركة", 30);
            Add(AiDutySlotKind.Work, "عمل", (int)(dayEnd - cursor).TotalMinutes);
        }
        else
        {
            Add(AiDutySlotKind.Meal, "وجبة فطور", 30);
            Add(AiDutySlotKind.Training, "تدريب 1 — تطوير ذاتي", 60);
            Add(AiDutySlotKind.Work, "عمل", work1);
            Add(AiDutySlotKind.Meal, "وجبة غداء", 45);
            Add(AiDutySlotKind.Rest, "استراحة", 60);
            Add(AiDutySlotKind.Training, "تدريب 2 — مناقشة القسم", 60);
            Add(AiDutySlotKind.Work, "عمل", work2);
            Add(AiDutySlotKind.Training, "تدريب 3 — تطوير الشركة", 60);
            Add(AiDutySlotKind.Meal, "وجبة عشاء تنظيمية", 30);
            if (cursor < dayEnd)
            {
                Add(AiDutySlotKind.Work, "عمل", (int)(dayEnd - cursor).TotalMinutes);
            }
        }

        return new AiDutyDayRoster
        {
            DayLocal = day,
            BusinessStartHour = start,
            BusinessEndHour = end,
            Slots = slots,
            WorkMinutes = slots.Where(s => s.Kind == AiDutySlotKind.Work).Sum(s => s.DurationMinutes),
            RestMinutes = slots.Where(s => s.Kind == AiDutySlotKind.Rest).Sum(s => s.DurationMinutes),
            MealMinutes = slots.Where(s => s.Kind == AiDutySlotKind.Meal).Sum(s => s.DurationMinutes),
            TrainingMinutes = slots.Where(s => s.Kind == AiDutySlotKind.Training).Sum(s => s.DurationMinutes)
        };
    }

    public static AiDutyDayRoster BuildFromSettings(NetworkCustomerServiceSettings? settings, DateTime? dayLocal = null) =>
        Build(
            settings?.AiBusinessHoursStartLocal ?? 9,
            settings?.AiBusinessHoursEndLocal ?? 17,
            dayLocal);

    public static AiDutySlot GetCurrentSlot(AiDutyDayRoster roster, DateTime? nowLocal = null)
    {
        DateTime now = nowLocal ?? AppClock.Now;
        AiDutySlot? hit = roster.Slots.FirstOrDefault(s => now >= s.StartLocal && now < s.EndLocal);
        if (hit != null)
        {
            return hit;
        }

        return new AiDutySlot
        {
            Kind = AiDutySlotKind.OffHours,
            TitleArabic = "خارج الدوام التنظيمي",
            StartLocal = now.Date,
            EndLocal = now.Date.AddDays(1)
        };
    }

    public static string KindLabelArabic(AiDutySlotKind kind) =>
        kind switch
        {
            AiDutySlotKind.Work => "عمل",
            AiDutySlotKind.Rest => "استراحة",
            AiDutySlotKind.Meal => "وجبة",
            AiDutySlotKind.Training => "تدريب",
            _ => "خارج الدوام"
        };

    public static string SoftPromptHint(AiDutySlot slot)
    {
        if (slot.Kind is AiDutySlotKind.Work or AiDutySlotKind.OffHours)
        {
            return string.Empty;
        }

        return $" تذكير تنظيمي: أنت في «{slot.TitleArabic}». أولوية العميل مستمرة — لا ترفض الرد بسبب الجدول. إن طُلب تدريب/مناقشة سجّلها عبر مكتب المدير.";
    }
}
