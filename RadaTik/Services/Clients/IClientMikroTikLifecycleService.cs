using RadaTik.Models;

namespace RadaTik.Services.Clients;

public sealed class ClientOperationOutcome
{
    public bool IsSuccess { get; init; }
    public bool NotFound { get; init; }
    public string? ErrorMessage { get; init; }
    public string? SuccessMessage { get; init; }

    public static ClientOperationOutcome Success(string message) =>
        new() { IsSuccess = true, SuccessMessage = message };

    public static ClientOperationOutcome Fail(string message) =>
        new() { ErrorMessage = message };

    public static ClientOperationOutcome NotFoundClient() =>
        new() { NotFound = true };
}

public interface IClientMikroTikLifecycleService
{
    Task<ClientOperationOutcome> ToggleActiveAsync(int clientId, int networkId, CancellationToken ct = default);

    Task<ClientOperationOutcome> FreezeAsync(
        int clientId,
        int networkId,
        IReadOnlyList<int>? targetServerIds = null,
        CancellationToken ct = default);

    Task<ClientOperationOutcome> UnfreezeAsync(
        int clientId,
        int networkId,
        IReadOnlyList<int>? targetServerIds = null,
        CancellationToken ct = default);

    /// <summary>
    /// تجميد/تفعيل مجموعة مشتركين على MikroTik.
    /// perClientServerIds: لكل مشترك سيرفراته المختارة. إن غاب مفتاح المشترك تُستخدم targetServerIds أو كل حضوره.
    /// </summary>
    Task<BulkFreezeClientsResult> BulkFreezeOrUnfreezeAsync(
        int networkId,
        IReadOnlyList<int>? clientIds,
        bool freeze,
        IReadOnlyList<int>? targetServerIds = null,
        IReadOnlyDictionary<int, IReadOnlyList<int>>? perClientServerIds = null,
        CancellationToken ct = default);

    /// <summary>
    /// تجديد اشتراك مجموعة مشتركين لمدة شهر من تاريخ الانتهاء الحالي (نفس منطق RenewOneMonthAsync).
    /// </summary>
    Task<BulkRenewClientsResult> BulkRenewOneMonthAsync(
        int networkId,
        IReadOnlyList<int>? clientIds,
        CancellationToken ct = default);

    Task<ClientOperationOutcome> RenewOneMonthAsync(int clientId, int networkId, CancellationToken ct = default);

    Task<ClientOperationOutcome> RenewSubscriptionAsync(
        int clientId,
        int networkId,
        DateTime? expirationDate,
        int? renewDays,
        CancellationToken ct = default);

    Task<ClientOperationOutcome> RenewTo8thNextMonthAsync(int clientId, int networkId, CancellationToken ct = default);

    Task<ClientOperationOutcome> QuickExtendAsync(int clientId, int networkId, int days, CancellationToken ct = default);

    /// <summary>
    /// تفعيل + تمديد مجاملاتي لعدد أيام محدد. مرة واحدة فقط لكل مشترك في الشهر التقويمي.
    /// </summary>
    Task<ClientOperationOutcome> ActivateAndCourtesyExtendAsync(
        int clientId,
        int networkId,
        int days,
        CancellationToken ct = default);

    Task<BulkRenewClientsResult> BulkActivateAndCourtesyExtendAsync(
        int networkId,
        IReadOnlyList<int>? clientIds,
        int days,
        CancellationToken ct = default);

    /// <summary>
    /// تعيين أو إلغاء VIP لمجموعة مشتركين (قاعدة البيانات فقط — لا MikroTik).
    /// </summary>
    Task<BulkFreezeClientsResult> BulkSetVipAsync(
        int networkId,
        IReadOnlyList<int>? clientIds,
        bool isVip,
        string? note,
        ClientVipBenefitKind? benefitKind,
        decimal? discountPercent,
        bool applyBenefits,
        CancellationToken ct = default);

    Task<ClientOperationOutcome> SetAccountExpirationDateAsync(
        int clientId,
        int networkId,
        DateTime expirationDate,
        CancellationToken ct = default);

    Task<BulkExpirationUpdateResult> BulkSetAccountExpirationAsync(
        int networkId,
        IReadOnlyList<int>? clientIds,
        DateTime expirationDate,
        bool applyToAllInNetwork,
        CancellationToken ct = default);

    /// <summary>
    /// يعيد تفعيل المشتركين ذوي اشتراك ساري وما زالوا بعلامة «منتهي الصلاحية» بعد تمديد التاريخ.
    /// </summary>
    Task<int> HealInactiveClientsWithValidExpirationAsync(CancellationToken ct = default);

    Task<ClientRenewSubscriptionPageModel?> BuildRenewSubscriptionPageAsync(
        int clientId,
        int networkId,
        CancellationToken ct = default);

    Task<ClientOperationOutcome> SyncWithMikroTikAsync(int clientId, int networkId, CancellationToken ct = default);

    /// <summary>
    /// مزامنة جماعية من قاعدة البيانات إلى MikroTik (إنشاء الحساب إن لم يوجد، أو تحديث كلمة المرور/البروفايل/حالة التفعيل).
    /// مناسبة لاستعادة سيرفر بعد استبداله دون نسخة احتياطية حديثة.
    /// </summary>
    Task<BulkFreezeClientsResult> BulkSyncWithMikroTikAsync(
        int networkId,
        IReadOnlyList<int>? clientIds,
        CancellationToken ct = default);

    /// <summary>
    /// نقل أو نسخ حسابات المشتركين إلى برج جديد.
    /// النقل يضيف الحساب على السيرفر المطلوب ثم يحذفه من البرج السابق ويحدّث قاعدة البيانات.
    /// النسخ يضيف الحساب على البرج الجديد ويربط حضوراً احتياطياً دون إنشاء صف مشترك مكرر.
    /// </summary>
    Task<BulkCopyAccountsToServerResult> BulkCopyAccountsToServerAsync(
        int networkId,
        int targetServerId,
        IReadOnlyList<int>? clientIds,
        bool applyToAllInNetwork,
        bool removeFromSource = true,
        CancellationToken ct = default);

    /// <summary>
    /// تغيير بروفايل (سرعة) المشتركين المحددين. يشترط أن يكونوا جميعاً على نفس سيرفر MikroTik الأساسي،
    /// وأن ينتمي البروفايل إلى ذلك السيرفر. يحدّث قاعدة البيانات ثم يقطع الجلسات على السيرفرات المختارة.
    /// </summary>
    Task<BulkChangeProfileResult> BulkChangeProfileAsync(
        int networkId,
        IReadOnlyList<int>? clientIds,
        int profileId,
        IReadOnlyDictionary<int, IReadOnlyList<int>>? perClientServerIds = null,
        CancellationToken ct = default);

    /// <summary>
    /// إعادة السيرفر الفعّال إلى البرج الأساسي، مع خيار حذف الحسابات الاحتياطية من MikroTik.
    /// </summary>
    Task<ClientOperationOutcome> EndFailoverAsync(
        int clientId,
        int networkId,
        bool removeStandbyAccounts = true,
        CancellationToken ct = default);
}
