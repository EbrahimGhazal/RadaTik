namespace RadaTik.ViewModels.Public;

/// <summary>إحصائيات اجتماعية لصفحة RadaTik العامة.</summary>
public sealed class PublicLandingStatsViewModel
{
    public long Visitors { get; init; }

    public int Companies { get; init; }

    public int Subscribers { get; init; }

    public long AppDownloads { get; init; }

    /// <summary>متوسط التقييم إن وُجد في الإعدادات (مثلاً 4.8).</summary>
    public decimal? RatingAverage { get; init; }

    /// <summary>عدد التقييمات إن وُجد.</summary>
    public int? RatingCount { get; init; }

    public bool HasRating =>
        RatingAverage is > 0 && RatingAverage <= 5;
}
