using RadaTik.Models;
using RadaTik.ViewModels.MikroTikServers;

namespace RadaTik.Services.MikroTik;

/// <summary>عمليات مستخدمي PPPoE على أجهزة MikroTik (بدون الاستيراد الجماعي).</summary>
public interface IMikroTikPppoeUserService
{
    Task<bool> UpdateUserFromAllUsers(EditMikroTikUserViewModel model);

    Task<bool> UpdateMikroTikUserProfile(EditMikroTikUserViewModel model);

    Task<bool> CheckProfileExistsInServer(int serverId, string profileName);

    Task<List<EditMikroTikUserViewModel>> GetAllUsersWithDetails(int serverId);

    Task<bool> CheckUserExists(string username, int serverId);

    Task<bool> AddPPPoEUser(Client client);

    Task<bool> AddPPPoEUser(Client client, CancellationToken ct);

    /// <summary>
    /// إضافة حسابات PPPoE دفعة واحدة إلى سيرفر محدد (اتصال واحد).
    /// الحساب الموجود مسبقاً يُتخطى، والفشل في سجل واحد لا يوقف الباقي.
    /// </summary>
    Task<BulkAddPppoeUsersResult> AddPPPoEUsersToServerAsync(
        int serverId,
        IReadOnlyList<Client> clients,
        CancellationToken ct = default);

    Task<bool> UpdatePPPoEUser(Client client);

    Task<bool> UpdatePPPoEUserWithOriginalUsername(Client client, string originalUsername);

    Task<bool> DeletePPPoEUser(string username, int serverId);

    /// <summary>حذف حسابات PPPoE دفعة واحدة من سيرفر محدد (اتصال واحد).</summary>
    Task<BulkDeletePppoeUsersResult> DeletePPPoEUsersFromServerAsync(
        int serverId,
        IReadOnlyList<string> usernames,
        CancellationToken ct = default);

    Task<Client?> GetPPPoEUserInfo(string username, int serverId);

    Task<List<Client>> GetActivePPPoEUsers(int serverId);

    /// <summary>
    /// أسماء الجلسات من <c>/ppp/active</c> لكل سيرفر (حقل name فقط، بالتوازي).
    /// </summary>
    Task<IReadOnlyDictionary<int, IReadOnlyList<string>>> GetActivePppSessionNamesByServerAsync(
        IReadOnlyCollection<int> serverIds,
        CancellationToken ct = default);

    /// <summary>
    /// قراءة سريعة لجلسات /ppp/active مع تمييز النجاح/الفشل لكل راوتر.
    /// يُستدعى <paramref name="onServerCompleted"/> فور انتهاء كل راوتر (للتحديث التدريجي).
    /// </summary>
    Task<IReadOnlyList<PppActiveSessionQueryResult>> QueryActivePppSessionNamesByServerAsync(
        IReadOnlyCollection<int> serverIds,
        CancellationToken ct = default,
        Func<PppActiveSessionQueryResult, CancellationToken, Task>? onServerCompleted = null);

    Task<List<Client>> GetAllPPPoEUsers(int serverId);

    Task<bool> DisconnectActiveUser(int serverId, string username);

    Task<bool> DisablePPPoEUser(int serverId, string username);

    Task<bool> EnablePPPoEUser(int serverId, string username);

    Task<bool> FreezeAccount(int serverId, string username);

    Task<bool> UnfreezeAccount(int serverId, string username);

    Task<bool> TestConnection(int serverId);

    Task<bool> RenewPPPoESubscription(string username, int serverId, DateTime? newExpirationDate);

    Task<bool> RenewSubscriptionTo8thNextMonth(string username, int serverId);

    Task<ExpiredAccountsResult> CheckAndDisableExpiredAccounts();
}
