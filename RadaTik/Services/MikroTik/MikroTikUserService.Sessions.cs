using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Services;
using RadaTik.Services.Clients;
using RadaTik.ViewModels.MikroTikServers;
using System.Collections.Concurrent;
using System.Globalization;
using tik4net;
using RadaTik.Security;

namespace RadaTik.Services.MikroTik;

public sealed partial class MikroTikUserService
{
    public async Task<bool> DeletePPPoEUser(string username, int serverId)
    {
        _logger.LogInformation("🔍 بدء حذف مستخدم من المايكروتك: {Username}", username);

        MikroTikServer? server = await _context.MikroTikServers.FindAsync(serverId);
        if (server is null)
        {
            throw new InvalidOperationException("الخادم غير موجود");
        }

        try
        {
            using ITikConnection connection = _connection.CreateConnectionWithRetry(server);
            ITikReSentence? targetUser = MikroTikApiSupport.FindByName(
                connection,
                "/ppp/secret/print",
                username);

            if (targetUser is null)
            {
                _logger.LogWarning("⚠️ المستخدم {Username} غير موجود في المايكروتك", username);
                return true;
            }

            string userId = MikroTikApiSupport.GetSafeValue(targetUser, ".id");
            ITikCommand deleteCmd = connection.CreateCommand("/ppp/secret/remove");
            deleteCmd.AddParameter(".id", userId);
            try
            {
                deleteCmd.ExecuteNonQuery();
            }
            catch (Exception cmdEx) when (cmdEx.Message.Contains("!empty", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogWarning("تم تجاهل !empty أثناء حذف {Username} — يُعتبر الحذف ناجحاً", username);
            }

            _logger.LogInformation("✅ تم حذف المستخدم {Username} من المايكروتك بنجاح", username);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ خطأ في حذف المستخدم من المايكروتك: {Message}", ex.Message);
            throw;
        }
    }

    public async Task<BulkDeletePppoeUsersResult> DeletePPPoEUsersFromServerAsync(
        int serverId,
        IReadOnlyList<string> usernames,
        CancellationToken ct = default)
    {
        string[] names = (usernames ?? Array.Empty<string>())
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (names.Length == 0)
        {
            return new BulkDeletePppoeUsersResult { Success = true, Message = "لا توجد حسابات للحذف." };
        }

        MikroTikServer? server = await _context.MikroTikServers.FirstOrDefaultAsync(s => s.Id == serverId, ct);
        if (server is null)
        {
            return BulkDeletePppoeUsersResult.Fail("الخادم غير موجود");
        }

        ITikConnection? connection = null;
        try
        {
            connection = _connection.CreateConnectionWithRetry(server);
            ITikCommand findCmd = connection.CreateCommand("/ppp/secret/print");
            Dictionary<string, string> idsByName = findCmd.ExecuteList()
                .Select(row => (
                    Name: MikroTikApiSupport.GetSafeValue(row, "name"),
                    Id: MikroTikApiSupport.GetSafeValue(row, ".id")))
                .Where(row => !string.IsNullOrWhiteSpace(row.Name) && !string.IsNullOrWhiteSpace(row.Id))
                .GroupBy(row => row.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase);

            int deleted = 0;
            int notFound = 0;
            int failed = 0;
            List<string> errors = [];

            foreach (string userName in names)
            {
                ct.ThrowIfCancellationRequested();
                if (!idsByName.TryGetValue(userName, out string? secretId))
                {
                    notFound++;
                    continue;
                }

                try
                {
                    ITikCommand deleteCmd = connection.CreateCommand("/ppp/secret/remove");
                    deleteCmd.AddParameter(".id", secretId);
                    deleteCmd.ExecuteNonQuery();
                    deleted++;
                }
                catch (Exception cmdEx) when (cmdEx.Message.Contains("!empty", StringComparison.Ordinal))
                {
                    deleted++;
                }
                catch (Exception cmdEx)
                {
                    failed++;
                    errors.Add($"{userName}: {cmdEx.Message}");
                    _logger.LogWarning(cmdEx, "فشل حذف الحساب {UserName} من السيرفر {ServerId}", userName, serverId);
                }
            }

            return new BulkDeletePppoeUsersResult
            {
                Success = true,
                DeletedCount = deleted,
                NotFoundCount = notFound,
                FailedCount = failed,
                Errors = errors,
                Message = $"تم حذف {deleted} حساباً من السيرفر."
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "فشل حذف الحسابات من سيرفر MikroTik {ServerId}", serverId);
            return BulkDeletePppoeUsersResult.Fail(
                MikroTikErrorFormatter.Format("تعذر حذف الحسابات من البرج القديم", ex.Message));
        }
        finally
        {
            connection?.Dispose();
        }
    }

    /// <summary>
    /// جلب معلومات مستخدم من المايكروتك
    /// </summary>
    public async Task<Client?> GetPPPoEUserInfo(string username, int serverId)
    {
        _logger.LogInformation("🔍 جلب معلومات مستخدم من المايكروتك: {Username}", username);

        MikroTikServer? server = await _context.MikroTikServers.FindAsync(serverId);
        if (server is null)
        {
            throw new InvalidOperationException("الخادم غير موجود");
        }

        try
        {
            using ITikConnection connection = _connection.CreateConnectionWithRetry(server);
            {
                ITikCommand findCmd = connection.CreateCommand("/ppp/secret/print");
                IEnumerable<ITikReSentence> allUsers = findCmd.ExecuteList();
                ITikReSentence? targetUser = allUsers.FirstOrDefault(u => MikroTikApiSupport.GetSafeValue(u, "name") == username);

                if (targetUser is null)
                {
                    return null;
                }

                Client client = new()
                {
                    UserName = MikroTikApiSupport.GetSafeValue(targetUser, "name"),
                    Password = MikroTikSecretPassword.ReadFromRouter(MikroTikApiSupport.GetSafeValue(targetUser, "password")),
                    Service = MikroTikApiSupport.GetSafeValue(targetUser, "service"),
                    Address = MikroTikApiSupport.GetSafeValue(targetUser, "remote-address"),
                    ProfileName = MikroTikApiSupport.GetSafeValue(targetUser, "profile"),
                    ConnectionStatus = MikroTikApiSupport.GetSafeValue(targetUser, "disabled") == "true" ? "معطل" : "مفعل"
                };

                return client;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ خطأ في جلب معلومات المستخدم من المايكروتك: {Message}", ex.Message);
            throw new InvalidOperationException("خطأ في جلب معلومات المستخدم من المايكروتك", ex);
        }
    }

    /// <summary>
    /// جلب المستخدمين النشطين (المتصلين حالياً)
    /// </summary>
    public async Task<List<Client>> GetActivePPPoEUsers(int serverId)
    {
        _logger.LogInformation("🔍 بدء جلب المستخدمين النشطين للخادم {ServerId}", serverId);

        List<Client> result = [];

        MikroTikServer? server = await _context.MikroTikServers.FindAsync(serverId);
        if (server is null)
        {
            _logger.LogError("❌ الخادم غير موجود: {ServerId}", serverId);
            throw new InvalidOperationException("الخادم غير موجود");
        }

        _logger.LogInformation("🔗 محاولة الاتصال بالخادم: {Host}:{Port} باسم {User}", server.Host, server.Port, server.User);

        try
        {
            using ITikConnection connection = _connection.CreateConnectionWithRetry(server);
            {
                _logger.LogInformation("✅ تم إنشاء الاتصال بنجاح");

                ITikCommand activeCmd = connection.CreateCommand("/ppp/active/print");
                IEnumerable<ITikReSentence> activeRows = activeCmd.ExecuteList();

                _logger.LogInformation("📊 تم العثور على {Count} مستخدم نشط", activeRows.Count());

                foreach (ITikReSentence? row in activeRows)
                {
                    string username = MikroTikApiSupport.GetSafeValue(row, "name");
                    _logger.LogDebug("مستخدم نشط: {Username}", username);

                    Client client = new()
                    {
                        UserName = username,
                        Address = MikroTikApiSupport.GetSafeValue(row, "address"),
                        Uptime = MikroTikApiSupport.GetSafeValue(row, "uptime"),
                        Service = MikroTikApiSupport.GetSafeValue(row, "service"),
                        ConnectionStatus = "نشط",
                        MacAddress = MikroTikApiSupport.GetSafeValue(row, "caller-id"),
                        MikroTikServerId = serverId,
                        LastUpdated = DateTime.Now
                    };

                    result.Add(client);
                }

                _logger.LogInformation("✅ تم جلب {Count} مستخدم نشط من الخادم {Host}", result.Count, server.Host);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ خطأ في الاتصال بالخادم {Host}: {Message}", server.Host, ex.Message);
            throw new InvalidOperationException(
                MikroTikErrorFormatter.Format($"خطأ في الاتصال بالخادم {server.Host}", ex),
                ex);
        }

        return result;
    }

    public async Task<IReadOnlyDictionary<int, IReadOnlyList<string>>> GetActivePppSessionNamesByServerAsync(
        IReadOnlyCollection<int> serverIds,
        CancellationToken ct = default)
    {
        IReadOnlyList<PppActiveSessionQueryResult> results =
            await QueryActivePppSessionNamesByServerAsync(serverIds, ct);
        return results.ToDictionary(result => result.ServerId, result => result.Names);
    }

    public async Task<IReadOnlyList<PppActiveSessionQueryResult>> QueryActivePppSessionNamesByServerAsync(
        IReadOnlyCollection<int> serverIds,
        CancellationToken ct = default,
        Func<PppActiveSessionQueryResult, CancellationToken, Task>? onServerCompleted = null)
    {
        if (serverIds.Count == 0)
        {
            return [];
        }

        List<int> distinctIds = serverIds.Distinct().ToList();
        List<MikroTikServer> servers = await _context.MikroTikServers
            .AsNoTracking()
            .Where(s => s.IsActive && distinctIds.Contains(s.Id))
            .ToListAsync(ct);

        ConcurrentBag<PppActiveSessionQueryResult> results = [];
        // توازٍ محدود: جلسات API على MikroTik قليلة؛ الضغط الزائد يسبب Read timeout و«غير متصل» كاذب.
        using SemaphoreSlim gate = new(3);
        await Task.WhenAll(servers.Select(async server =>
        {
            await gate.WaitAsync(ct);
            try
            {
                PppActiveSessionQueryResult result = await ReadActiveSessionNamesQuickAsync(server, ct);
                results.Add(result);
                if (onServerCompleted is not null)
                {
                    await onServerCompleted(result, ct);
                }
            }
            finally
            {
                gate.Release();
            }
        }));

        return results.ToList();
    }

    private async Task<PppActiveSessionQueryResult> ReadActiveSessionNamesQuickAsync(
        MikroTikServer server,
        CancellationToken ct)
    {
        try
        {
            Task<IReadOnlyList<string>> read = Task.Run(() => ReadActiveSessionNamesQuick(server), ct);
            IReadOnlyList<string> names = await read.WaitAsync(
                TimeSpan.FromMilliseconds(MikroTikConnectionSupport.QuickReadDeadlineMs),
                ct);
            _logger.LogInformation(
                "PPP active: السيرفر {ServerId} ({Host}:{Port}) sessions={Count}",
                server.Id,
                server.Host,
                server.Port,
                names.Count);
            return new PppActiveSessionQueryResult(server.Id, names, Succeeded: true);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "تعذر جلب جلسات /ppp/active من السيرفر {ServerId} ({Host})",
                server.Id,
                server.Host);
            return new PppActiveSessionQueryResult(server.Id, [], Succeeded: false);
        }
    }

    private IReadOnlyList<string> ReadActiveSessionNamesQuick(MikroTikServer server)
    {
        using ITikConnection connection = _connection.CreateQuickReadConnection(server);
        // بدون .proplist: على RouterOS 7 بعض المنافذ ترجع جملاً بلا name عند تقييد الحقول → 0 جلسات و«غير متصل» كاذب.
        IReadOnlyList<ITikReSentence> rows = MikroTikApiSupport.PrintList(connection, "/ppp/active/print");
        List<string> names = [];
        foreach (ITikReSentence row in rows)
        {
            string username = MikroTikApiSupport.GetSafeValue(row, "name");
            if (!string.IsNullOrWhiteSpace(username))
            {
                names.Add(username);
            }
        }

        // احتياط: إن رجعت القائمة فارغة جرّب .proplist=name (بعض الإصدارات أسرع بهذا الشكل).
        if (names.Count == 0)
        {
            rows = MikroTikApiSupport.PrintList(connection, "/ppp/active/print", "name");
            foreach (ITikReSentence row in rows)
            {
                string username = MikroTikApiSupport.GetSafeValue(row, "name");
                if (!string.IsNullOrWhiteSpace(username))
                {
                    names.Add(username);
                }
            }
        }

        return names;
    }

    /// <summary>
    /// جلب جميع مستخدمي PPPoE (من الإعدادات)
    /// </summary>
    public async Task<List<Client>> GetAllPPPoEUsers(int serverId)
    {
        _logger.LogInformation("🔍 بدء جلب جميع المستخدمين للخادم {ServerId}", serverId);

        MikroTikServer? server = await _context.MikroTikServers.FindAsync(serverId);
        if (server is null)
        {
            _logger.LogError("❌ الخادم غير موجود: {ServerId}", serverId);
            throw new InvalidOperationException("الخادم غير موجود");
        }

        _logger.LogInformation("🔗 محاولة الاتصال بالخادم: {Host}:{Port} باسم {User}", server.Host, server.Port, server.User);

        try
        {
            List<Client> result = await _connection.ExecuteWithRetry(server, connection =>
            {
                ITikCommand secretCmd = connection.CreateCommand("/ppp/secret/print");
                IEnumerable<ITikReSentence> secretRows = secretCmd.ExecuteList();
                List<Client> users = [];

                _logger.LogInformation("📊 تم العثور على {Count} مستخدم في الإعدادات", secretRows.Count());

                foreach (ITikReSentence? row in secretRows)
                {
                    string username = MikroTikApiSupport.GetSafeValue(row, "name");
                    _logger.LogInformation("👤 معالجة المستخدم: {Username}", username);

                    Client client = new()
                    {
                        UserName = username,
                        Password = MikroTikSecretPassword.ReadFromRouter(MikroTikApiSupport.GetSafeValue(row, "password")),
                        Service = MikroTikApiSupport.GetSafeValue(row, "service"),
                        Address = MikroTikApiSupport.GetSafeValue(row, "remote-address"),
                        ProfileName = MikroTikApiSupport.GetSafeValue(row, "profile"),
                        ConnectionStatus = MikroTikApiSupport.GetSafeValue(row, "disabled") == "true" ? "معطل" : "مفعل",
                        MikroTikServerId = serverId,
                        LastUpdated = DateTime.Now
                    };

                    users.Add(client);
                }

                return users;
            }, maxRetries: 3);

            _logger.LogInformation("✅ تم جلب {Count} مستخدم من إعدادات الخادم {Host}", result.Count, server.Host);
            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ خطأ في الاتصال بالخادم {Host}: {Message}", server.Host, ex.Message);
            throw new InvalidOperationException(
                MikroTikErrorFormatter.Format($"خطأ في الاتصال بالخادم {server.Host}", ex),
                ex);
        }
    }

    /// <summary>
    /// قطع اتصال مستخدم نشط
    /// </summary>
    public async Task<bool> DisconnectActiveUser(int serverId, string username)
    {
        _logger.LogInformation("🔍 بدء قطع اتصال المستخدم النشط: {Username}", username);

        MikroTikServer? server = await _context.MikroTikServers.FindAsync(serverId);
        if (server is null)
        {
            _logger.LogError("❌ الخادم غير موجود: {ServerId}", serverId);
            throw new InvalidOperationException("الخادم غير موجود");
        }

        try
        {
            using ITikConnection connection = _connection.CreateConnectionWithRetry(server);
            {
                _logger.LogInformation("✅ تم إنشاء الاتصال بنجاح");

                ITikCommand findCmd = connection.CreateCommand("/ppp/active/print");
                IEnumerable<ITikReSentence> allSessions = findCmd.ExecuteList();
                ITikReSentence? targetSession = allSessions.FirstOrDefault(s => MikroTikApiSupport.GetSafeValue(s, "name") == username);

                if (targetSession is null)
                {
                    _logger.LogWarning("⚠️ لا يوجد اتصال نشط للمستخدم {Username}", username);
                    throw new InvalidOperationException($"لا يوجد اتصال نشط للمستخدم {username}");
                }

                string sessionId = MikroTikApiSupport.GetSafeValue(targetSession, ".id");

                ITikCommand disconnectCmd = connection.CreateCommand("/ppp/active/remove");
                disconnectCmd.AddParameter(".id", sessionId);
                disconnectCmd.ExecuteNonQuery();

                _logger.LogInformation("✅ تم قطع اتصال المستخدم {Username} بنجاح", username);
                return true;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ خطأ في قطع اتصال المستخدم {Username}: {Message}", username, ex.Message);
            throw new InvalidOperationException("خطأ في قطع اتصال المستخدم", ex);
        }
    }

    /// <summary>
    /// تجميد حساب مستخدم (تعطيل)
    /// </summary>
    public async Task<bool> DisablePPPoEUser(int serverId, string username)
    {
        _logger.LogInformation("🔍 بدء تجميد حساب المستخدم: {Username}", username);

        MikroTikServer? server = await _context.MikroTikServers.FindAsync(serverId);
        if (server is null)
        {
            _logger.LogError("❌ الخادم غير موجود: {ServerId}", serverId);
            throw new InvalidOperationException("الخادم غير موجود");
        }

        try
        {
            using ITikConnection connection = _connection.CreateConnectionWithRetry(server);
            {
                _logger.LogInformation("✅ تم إنشاء الاتصال بالخادم");

                ITikCommand findCmd = connection.CreateCommand("/ppp/secret/print");
                IEnumerable<ITikReSentence> allUsers = findCmd.ExecuteList();
                ITikReSentence? targetUser = allUsers.FirstOrDefault(u => MikroTikApiSupport.GetSafeValue(u, "name") == username);

                if (targetUser is null)
                {
                    _logger.LogWarning("⚠️ المستخدم {Username} غير موجود في المايكروتك", username);
                    throw new InvalidOperationException($"المستخدم {username} غير موجود في الخادم");
                }

                string userId = MikroTikApiSupport.GetSafeValue(targetUser, ".id");

                ITikCommand disableCmd = connection.CreateCommand("/ppp/secret/set");
                disableCmd.AddParameter(".id", userId);
                disableCmd.AddParameter("disabled", "yes");
                disableCmd.ExecuteNonQuery();

                _logger.LogInformation("✅ تم تجميد حساب المستخدم {Username} بنجاح", username);
                return true;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ خطأ في تجميد المستخدم {Username}: {Message}", username, ex.Message);
            throw new InvalidOperationException("خطأ في تجميد المستخدم", ex);
        }
    }

    /// <summary>
    /// تفعيل حساب مستخدم (إعادة التمكين)
    /// </summary>
    public async Task<bool> EnablePPPoEUser(int serverId, string username)
    {
        _logger.LogInformation("🔍 بدء تفعيل حساب المستخدم: {Username}", username);

        MikroTikServer? server = await _context.MikroTikServers.FindAsync(serverId);
        if (server is null)
        {
            _logger.LogError("❌ الخادم غير موجود: {ServerId}", serverId);
            throw new InvalidOperationException("الخادم غير موجود");
        }

        try
        {
            using ITikConnection connection = _connection.CreateConnectionWithRetry(server);
            {
                _logger.LogInformation("✅ تم إنشاء الاتصال بالخادم");

                ITikCommand findCmd = connection.CreateCommand("/ppp/secret/print");
                IEnumerable<ITikReSentence> allUsers = findCmd.ExecuteList();
                ITikReSentence? targetUser = allUsers.FirstOrDefault(u => MikroTikApiSupport.GetSafeValue(u, "name") == username);

                if (targetUser is null)
                {
                    _logger.LogWarning("⚠️ المستخدم {Username} غير موجود في المايكروتك", username);
                    throw new InvalidOperationException($"المستخدم {username} غير موجود في الخادم");
                }

                string userId = MikroTikApiSupport.GetSafeValue(targetUser, ".id");

                ITikCommand enableCmd = connection.CreateCommand("/ppp/secret/set");
                enableCmd.AddParameter(".id", userId);
                enableCmd.AddParameter("disabled", "no");
                enableCmd.ExecuteNonQuery();

                _logger.LogInformation("✅ تم تفعيل حساب المستخدم {Username} بنجاح", username);
                return true;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ خطأ في تفعيل المستخدم {Username}: {Message}", username, ex.Message);
            throw new InvalidOperationException("خطأ في تفعيل المستخدم", ex);
        }
    }

    /// <summary>
    /// تجميد الحساب مع قطع الاتصال الحالي
    /// </summary>
}
