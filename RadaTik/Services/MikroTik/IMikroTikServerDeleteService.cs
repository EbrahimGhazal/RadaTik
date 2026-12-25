namespace RadaTik.Services.MikroTik;

public sealed record MikroTikServerDeleteResult(bool Succeeded, string? ErrorMessage);

public interface IMikroTikServerDeleteService
{
    Task<MikroTikServerDeleteResult> DeleteAsync(int serverId, int networkId, CancellationToken cancellationToken = default);

    /// <summary>
    /// يربط مشتركي باقات الخادم المصدر بنسخ مطابقة على الخادم الهدف (بالكتالوج ثم بالاسم)،
    /// وينشئ الباقة على الهدف إن لم توجد. لا يحذف المشتركين.
    /// </summary>
    Task<MikroTikServerDeleteResult> RemapProfilesToServerAsync(
        int sourceServerId,
        int targetServerId,
        int networkId,
        CancellationToken cancellationToken = default);
}
