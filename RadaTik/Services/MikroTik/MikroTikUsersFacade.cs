using RadaTik.Models;
using RadaTik.ViewModels.MikroTikServers;

namespace RadaTik.Services.MikroTik;

/// <summary>
/// واجهة موحّدة لمستخدمي MikroTik خلف <see cref="IMikroTikPppoeUserService"/>
/// و <see cref="IMikroTikUserImportService"/> فقط (بدون concretes في الطبقات العليا).
/// </summary>
public sealed class MikroTikUsersFacade(IMikroTikPppoeUserService users, IMikroTikUserImportService import) : IMikroTikUsersService
{
    private readonly IMikroTikPppoeUserService _users = users;
    private readonly IMikroTikUserImportService _import = import;

    public Task<ImportUsersResult> ImportAllUsersToDatabase(int serverId, int networkId) =>
        _import.ImportAllUsersToDatabase(serverId, networkId);

    public Task<ImportUsersPreviewResult> BuildUsersImportPreviewAsync(int serverId, int networkId) =>
        _import.BuildUsersImportPreviewAsync(serverId, networkId);

    public Task<bool> UpdateUserFromAllUsers(EditMikroTikUserViewModel model) =>
        _users.UpdateUserFromAllUsers(model);

    public Task<bool> UpdateMikroTikUserProfile(EditMikroTikUserViewModel model) =>
        _users.UpdateMikroTikUserProfile(model);

    public Task<bool> CheckProfileExistsInServer(int serverId, string profileName) =>
        _users.CheckProfileExistsInServer(serverId, profileName);

    public Task<List<EditMikroTikUserViewModel>> GetAllUsersWithDetails(int serverId) =>
        _users.GetAllUsersWithDetails(serverId);

    public Task<bool> CheckUserExists(string username, int serverId) =>
        _users.CheckUserExists(username, serverId);

    public Task<bool> AddPPPoEUser(Client client) => _users.AddPPPoEUser(client);

    public Task<bool> AddPPPoEUser(Client client, CancellationToken ct) =>
        _users.AddPPPoEUser(client, ct);

    public Task<BulkAddPppoeUsersResult> AddPPPoEUsersToServerAsync(
        int serverId,
        IReadOnlyList<Client> clients,
        CancellationToken ct = default) =>
        _users.AddPPPoEUsersToServerAsync(serverId, clients, ct);

    public Task<bool> UpdatePPPoEUser(Client client) => _users.UpdatePPPoEUser(client);

    public Task<bool> UpdatePPPoEUserWithOriginalUsername(Client client, string originalUsername) =>
        _users.UpdatePPPoEUserWithOriginalUsername(client, originalUsername);

    public Task<bool> DeletePPPoEUser(string username, int serverId) =>
        _users.DeletePPPoEUser(username, serverId);

    public Task<BulkDeletePppoeUsersResult> DeletePPPoEUsersFromServerAsync(
        int serverId,
        IReadOnlyList<string> usernames,
        CancellationToken ct = default) =>
        _users.DeletePPPoEUsersFromServerAsync(serverId, usernames, ct);

    public Task<Client?> GetPPPoEUserInfo(string username, int serverId) =>
        _users.GetPPPoEUserInfo(username, serverId);

    public Task<List<Client>> GetActivePPPoEUsers(int serverId) =>
        _users.GetActivePPPoEUsers(serverId);

    public Task<IReadOnlyDictionary<int, IReadOnlyList<string>>> GetActivePppSessionNamesByServerAsync(
        IReadOnlyCollection<int> serverIds,
        CancellationToken ct = default) =>
        _users.GetActivePppSessionNamesByServerAsync(serverIds, ct);

    public Task<IReadOnlyList<PppActiveSessionQueryResult>> QueryActivePppSessionNamesByServerAsync(
        IReadOnlyCollection<int> serverIds,
        CancellationToken ct = default,
        Func<PppActiveSessionQueryResult, CancellationToken, Task>? onServerCompleted = null) =>
        _users.QueryActivePppSessionNamesByServerAsync(serverIds, ct, onServerCompleted);

    public Task<List<Client>> GetAllPPPoEUsers(int serverId) =>
        _users.GetAllPPPoEUsers(serverId);

    public Task<bool> DisconnectActiveUser(int serverId, string username) =>
        _users.DisconnectActiveUser(serverId, username);

    public Task<bool> DisablePPPoEUser(int serverId, string username) =>
        _users.DisablePPPoEUser(serverId, username);

    public Task<bool> EnablePPPoEUser(int serverId, string username) =>
        _users.EnablePPPoEUser(serverId, username);

    public Task<bool> FreezeAccount(int serverId, string username) =>
        _users.FreezeAccount(serverId, username);

    public Task<bool> UnfreezeAccount(int serverId, string username) =>
        _users.UnfreezeAccount(serverId, username);

    public Task<bool> TestConnection(int serverId) => _users.TestConnection(serverId);

    public Task<bool> RenewPPPoESubscription(string username, int serverId, DateTime? newExpirationDate) =>
        _users.RenewPPPoESubscription(username, serverId, newExpirationDate);

    public Task<bool> RenewSubscriptionTo8thNextMonth(string username, int serverId) =>
        _users.RenewSubscriptionTo8thNextMonth(username, serverId);

    public Task<ExpiredAccountsResult> CheckAndDisableExpiredAccounts() =>
        _users.CheckAndDisableExpiredAccounts();
}
