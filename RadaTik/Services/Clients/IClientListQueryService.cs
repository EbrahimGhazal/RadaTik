using System.Security.Claims;
using RadaTik.Models;

namespace RadaTik.Services.Clients;

public interface IClientListQueryService
{
    Task<ClientIndexPageModel> BuildIndexPageAsync(
        ApplicationUser user,
        ClaimsPrincipal principal,
        IReadOnlyList<string> userRoles,
        int? selectedNetworkId,
        ClientIndexListQuery? query = null,
        CancellationToken ct = default);

    /// <summary>صفحة صفوف مطابقة للبحث/الفلتر/الترتيب الحالي.</summary>
    Task<ClientIndexPageModel> BuildIndexRowsWindowAsync(
        ApplicationUser user,
        ClaimsPrincipal principal,
        IReadOnlyList<string> userRoles,
        int? selectedNetworkId,
        ClientIndexListQuery query,
        CancellationToken ct = default);

    /// <summary>كل المعرّفات المطابقة للبحث والفلتر — لتحديد الكل عبر الصفحات.</summary>
    Task<IReadOnlyList<ClientIndexMatchItem>> GetMatchingClientsAsync(
        ApplicationUser user,
        ClaimsPrincipal principal,
        IReadOnlyList<string> userRoles,
        int? selectedNetworkId,
        ClientIndexListQuery query,
        CancellationToken ct = default);

    /// <summary>سيرفرات الحضور لصف واحد — تُجلب عند الحاجة (لوحة/نسخ) وليس في أول رسم.</summary>
    Task<IReadOnlyList<ClientPresenceServerItem>> GetPresenceServersAsync(
        int clientId,
        CancellationToken ct = default);

    /// <summary>
    /// يجلب معرّفات المشتركين المتصلين حالياً من اللقطة المخزّنة (مع تحديث خلفي).
    /// </summary>
    Task<HashSet<int>> GetLiveConnectedClientIdsAsync(
        int networkId,
        bool forceRefresh = false,
        CancellationToken ct = default);

    Task<ClientLiveConnectionStatus> GetLiveConnectionStatusAsync(
        int networkId,
        bool forceRefresh = false,
        CancellationToken ct = default);

    /// <summary>
    /// حالة اتصال مشترك واحد مع السيرفرات التي ظهرت جلسته النشطة عليها.
    /// </summary>
    Task<ClientLiveSessionInfo> GetClientLiveSessionAsync(
        int networkId,
        Client client,
        bool forceRefresh = false,
        CancellationToken ct = default);

    Task<ClientDetailsPageModel> BuildDetailsPageAsync(
        int clientId,
        ApplicationUser user,
        ClaimsPrincipal principal,
        IReadOnlyList<string> userRoles,
        bool canLoadMikroTikInfo,
        CancellationToken ct = default);
}
