namespace RadaTik.Services.MikroTikSync;

/// <summary>
/// طابور مهام مزامنة MikroTik - يُغذَّى عند SaveChanges ويستهلكه BackgroundService
/// </summary>
public interface IMikroTikSyncQueue
{
    /// <summary>
    /// إضافة مهمة مزامنة إلى الطابور
    /// </summary>
    ValueTask EnqueueAsync(MikroTikSyncJob job, CancellationToken cancellationToken = default);

    /// <summary>
    /// استهلاك المهمة التالية (يُستدعى من BackgroundService، ينتظر حتى تصل مهمة أو إلغاء)
    /// </summary>
    ValueTask<MikroTikSyncJob> DequeueAsync(CancellationToken cancellationToken = default);

    /// <summary>تأكيد نجاح المهمة حتى لا تُعاد بعد إعادة التشغيل.</summary>
    ValueTask CompleteAsync(MikroTikSyncJob job, CancellationToken cancellationToken = default);

    /// <summary>تسجيل فشل المهمة مع إعادة محاولة محدودة.</summary>
    ValueTask FailAsync(MikroTikSyncJob job, string error, CancellationToken cancellationToken = default);
}
