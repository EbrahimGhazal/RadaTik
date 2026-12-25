namespace RadaTik.Services.Clients;

public interface IClientImportOrchestrator
{
    Task<ClientImportPageModel> BuildImportPageAsync(int networkId, CancellationToken ct = default);

    Task<ClientImportFromServerViewModel> BuildImportFromServerViewAsync(int networkId, CancellationToken ct = default);

    Task<MikroTikServerUsersImportContext> BuildServerUsersImportContextAsync(
        int serverId,
        int networkId,
        CancellationToken ct = default);

    /// <summary>
    /// يعيد محاولة الاتصال بالسيرفر وتحديث معاينة الاستيراد (مهلة أطول من المعاينة الجماعية).
    /// </summary>
    Task<MikroTikServerUsersImportContext?> ReconnectServerPreviewAsync(
        int serverId,
        int networkId,
        CancellationToken ct = default);

    Task<ClientImportOutcome> ExecuteImportAsync(
        int serverId,
        int networkId,
        string actorUserId,
        bool rejectWhenProfilesMissing,
        bool skipLivePreview = false,
        int? expectedBillableCount = null,
        CancellationToken ct = default);
}
