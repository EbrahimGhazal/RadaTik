using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace RadaTik.Models;

public enum ClientRecurringSpeedStatus
{
    Active = 0,
    Completed = 1,
    Cancelled = 2,
    Failed = 3
}

/// <summary>
/// جدولة سرعة دورية: تطبيق بروفايل بديل ضمن أيام/ساعات محددة لفترة صلاحية، ثم الرجوع خارج النافذة.
/// </summary>
public class ClientRecurringSpeedSchedule
{
    [Key]
    public int Id { get; set; }

    [Required]
    public int ClientId { get; set; }

    [Required]
    public int NetworkId { get; set; }

    [Required]
    public int OriginalProfileId { get; set; }

    [Required]
    public int ScheduledProfileId { get; set; }

    /// <summary>
    /// أيام الأسبوع كقناع بتات: الأحد=1، الإثنين=2، … السبت=64.
    /// </summary>
    public int DaysOfWeekMask { get; set; }

    public TimeSpan WindowStart { get; set; }

    public TimeSpan WindowEnd { get; set; }

    public DateTime ValidFrom { get; set; }

    public DateTime ValidTo { get; set; }

    public ClientRecurringSpeedStatus Status { get; set; } = ClientRecurringSpeedStatus.Active;

    /// <summary>هل البروفايل المجدول مطبّق حالياً على المشترك؟</summary>
    public bool IsCurrentlyApplied { get; set; }

    public DateTime? LastAppliedAt { get; set; }

    public DateTime? LastRevertedAt { get; set; }

    [StringLength(450)]
    public string? CreatedByUserId { get; set; }

    [StringLength(500)]
    public string? Notes { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public DateTime? CompletedAt { get; set; }

    [StringLength(1000)]
    public string? LastError { get; set; }

    [ForeignKey(nameof(ClientId))]
    public virtual Client? Client { get; set; }

    [ForeignKey(nameof(OriginalProfileId))]
    public virtual Profile? OriginalProfile { get; set; }

    [ForeignKey(nameof(ScheduledProfileId))]
    public virtual Profile? ScheduledProfile { get; set; }

    [ForeignKey(nameof(CreatedByUserId))]
    public virtual ApplicationUser? CreatedBy { get; set; }

    public static int DayToBit(DayOfWeek day) => 1 << (int)day;

    public static bool IncludesDay(int mask, DayOfWeek day) => (mask & DayToBit(day)) != 0;

    public static int BuildMask(IEnumerable<DayOfWeek> days)
    {
        int mask = 0;
        foreach (DayOfWeek day in days.Distinct())
        {
            mask |= DayToBit(day);
        }

        return mask;
    }

    /// <summary>
    /// هل الآن داخل نافذة اليوم؟ يدعم النوافذ الليلية (مثال 22:00→06:00).
    /// </summary>
    public bool IsInsideWindow(DateTime now)
    {
        if (Status != ClientRecurringSpeedStatus.Active)
        {
            return false;
        }

        if (now.Date < ValidFrom.Date || now.Date > ValidTo.Date)
        {
            return false;
        }

        if (!IncludesDay(DaysOfWeekMask, now.DayOfWeek))
        {
            return false;
        }

        TimeSpan t = now.TimeOfDay;
        if (WindowStart == WindowEnd)
        {
            return true; // يوم كامل
        }

        if (WindowStart < WindowEnd)
        {
            return t >= WindowStart && t < WindowEnd;
        }

        // نافذة ليلية تعبر منتصف الليل
        return t >= WindowStart || t < WindowEnd;
    }
}
