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
    public async Task<bool> FreezeAccount(int serverId, string username)
    {
        _logger.LogInformation("🔍 بدء تجميد الحساب مع قطع الاتصال: {Username}", username);

        try
        {
            try
            {
                await DisconnectActiveUser(serverId, username);
                _logger.LogInformation("✅ تم قطع الاتصال النشط للمستخدم {Username}", username);
            }
            catch (Exception ex)
            {
                _logger.LogWarning("⚠️ لا يوجد اتصال نشط لقطعه للمستخدم {Username}: {Message}", username, ex.Message);
            }

            await DisablePPPoEUser(serverId, username);

            _logger.LogInformation("✅ تم تجميد الحساب بنجاح للمستخدم {Username}", username);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ خطأ في تجميد الحساب: {Message}", ex.Message);
            throw new InvalidOperationException("خطأ في تجميد الحساب", ex);
        }
    }

    /// <summary>
    /// تفعيل الحساب
    /// </summary>
    public async Task<bool> UnfreezeAccount(int serverId, string username)
    {
        _logger.LogInformation("🔍 بدء تفعيل الحساب: {Username}", username);

        try
        {
            await EnablePPPoEUser(serverId, username);

            _logger.LogInformation("✅ تم تفعيل الحساب بنجاح للمستخدم {Username}", username);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ خطأ في تفعيل الحساب: {Message}", ex.Message);
            throw new InvalidOperationException("خطأ في تفعيل الحساب", ex);
        }
    }

    /// <summary>
    /// اختبار الاتصال بالخادم
    /// </summary>
    public async Task<bool> TestConnection(int serverId)
    {
        _logger.LogInformation("🔍 بدء اختبار الاتصال للخادم {ServerId}", serverId);

        MikroTikServer? server = await _context.MikroTikServers.FindAsync(serverId);
        if (server is null)
        {
            _logger.LogError("❌ الخادم غير موجود: {ServerId}", serverId);
            return false;
        }

        _logger.LogInformation("🔗 اختبار الاتصال بـ {Host}:{Port} باسم {User}", server.Host, server.Port, server.User);

        try
        {
            using ITikConnection connection = _connection.CreateConnectionWithRetry(server);
            {
                ITikCommand cmd = connection.CreateCommand("/system/resource/print");
                IEnumerable<ITikReSentence> result = cmd.ExecuteList();

                bool success = result.Any();
                _logger.LogInformation("نتيجة اختبار الاتصال: {Success}", success ? "نجح" : "فشل");

                return success;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ فشل اختبار الاتصال بالخادم {Host}: {Message}", server.Host, ex.Message);
            return false;
        }
    }

    /// <summary>
    /// تجديد اشتراك مستخدم PPPoE - تحديث تاريخ انتهاء الصلاحية
    /// </summary>
    public async Task<bool> RenewPPPoESubscription(string username, int serverId, DateTime? newExpirationDate)
    {
        _logger.LogInformation("🔄 بدء تجديد اشتراك المستخدم: {Username}", username);

        if (newExpirationDate is null)
        {
            throw new InvalidOperationException("يجب تحديد تاريخ انتهاء الصلاحية الجديد");
        }

        MikroTikServer? server = await _context.MikroTikServers.FindAsync(serverId);
        if (server is null)
        {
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

                _logger.LogInformation("✅ تم تجديد اشتراك المستخدم {Username} حتى تاريخ {NewExpirationDate}", username, newExpirationDate.Value.ToString("yyyy/MM/dd"));

                // التجديد = إعادة الخدمة. لا نقارن بتاريخ منتصف الليل مع DateTime.Now لأن
                // تاريخ الانتهاء يُخزَّن غالباً 00:00 ويُطبَّق وقت الفصل لاحقاً في التطبيق.
                ITikCommand setCmd = connection.CreateCommand("/ppp/secret/set");
                setCmd.AddParameter(".id", userId);
                setCmd.AddParameter("disabled", "no");
                setCmd.ExecuteNonQuery();
                _logger.LogInformation("✅ تم تفعيل الحساب في MikroTik بعد التجديد");

                return true;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ خطأ في تجديد الاشتراك: {Message}", ex.Message);
            throw new InvalidOperationException("خطأ في تجديد الاشتراك", ex);
        }
    }

    /// <summary>
    /// تجديد اشتراك حتى تاريخ 8 من الشهر القادم
    /// </summary>
    public async Task<bool> RenewSubscriptionTo8thNextMonth(string username, int serverId)
    {
        DateTime today = DateTime.Now;
        DateTime nextMonth = today.AddMonths(1);
        DateTime renewalDate = new(nextMonth.Year, nextMonth.Month, 8);

        return await RenewPPPoESubscription(username, serverId, renewalDate);
    }

    private async Task DisableExpiredOnPresenceServersAsync(
        int clientId,
        string username,
        int? homeServerId,
        int? activeServingServerId)
    {
        IReadOnlyList<int> serverIds = await ClientServerPresenceHelper.GetPppoeServerIdsAsync(
            _context,
            clientId,
            homeServerId,
            activeServingServerId);

        if (serverIds.Count == 0)
        {
            return;
        }

        int criticalServerId = activeServingServerId is int active && active > 0
            ? active
            : homeServerId is int home && home > 0
                ? home
                : serverIds[0];

        List<string> errors = [];
        HashSet<int> failedServerIds = [];
        foreach (int serverId in serverIds)
        {
            try
            {
                await DisableExpiredAccount(username, serverId);
            }
            catch (Exception ex)
            {
                failedServerIds.Add(serverId);
                errors.Add($"سيرفر {serverId}: {ex.Message}");
            }
        }

        if (failedServerIds.Contains(criticalServerId) || errors.Count == serverIds.Count)
        {
            throw new InvalidOperationException(
                "فشل إيقاف الحساب المنتهي على MikroTik. " + string.Join("؛ ", errors.Take(3)));
        }
    }

    private async Task ReenableExpiredOnPresenceServersAsync(
        int clientId,
        string username,
        int? homeServerId,
        int? activeServingServerId)
    {
        IReadOnlyList<int> serverIds = await ClientServerPresenceHelper.GetPppoeServerIdsAsync(
            _context,
            clientId,
            homeServerId,
            activeServingServerId);

        foreach (int serverId in serverIds)
        {
            try
            {
                await EnablePPPoEUser(serverId, username);
                _logger.LogWarning(
                    "أُلغي تعطيل {UserName}: اكتُشف تجديد أثناء الفصل وأُعيد التفعيل على السيرفر {ServerId}",
                    username,
                    serverId);
            }
            catch (Exception healEx)
            {
                _logger.LogError(
                    healEx,
                    "فشل إعادة تفعيل {UserName} على السيرفر {ServerId} بعد سباق التجديد",
                    username,
                    serverId);
            }
        }
    }

    private async Task DisableExpiredAccount(string username, int serverId)
    {
        MikroTikServer? server = await _context.MikroTikServers.FindAsync(serverId);
        if (server is null)
        {
            throw new InvalidOperationException("الخادم غير موجود");
        }

        try
        {
            using ITikConnection connection = _connection.CreateConnectionWithRetry(server);

            ITikCommand findCmd = connection.CreateCommand("/ppp/secret/print");
            IEnumerable<ITikReSentence> allUsers = findCmd.ExecuteList();
            ITikReSentence? targetUser = allUsers.FirstOrDefault(u => MikroTikApiSupport.GetSafeValue(u, "name") == username);
            if (targetUser is not null)
            {
                string userId = MikroTikApiSupport.GetSafeValue(targetUser, ".id");
                ITikCommand setCmd = connection.CreateCommand("/ppp/secret/set");
                setCmd.AddParameter(".id", userId);
                setCmd.AddParameter("disabled", "yes");
                setCmd.ExecuteNonQuery();
                _logger.LogInformation("تم إيقاف الحساب {Username} في MikroTik", username);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "خطأ في إيقاف الحساب {Username} في MikroTik", username);
            throw;
        }
    }

    /// <summary>
    /// التحقق من الحسابات المنتهية الصلاحية وإيقافها تلقائياً
    /// </summary>
    public async Task<ExpiredAccountsResult> CheckAndDisableExpiredAccounts()
    {
        _logger.LogInformation("🔍 بدء التحقق من الحسابات المنتهية الصلاحية");

        ExpiredAccountsResult result = new()
        {
            CheckDate = DateTime.Now
        };

        try
        {
            DateTime businessNow = SubscriptionCutoff.Now();
            List<int> candidateIds = await _context.Clients
                .AsNoTracking()
                .Where(c => c.AccountExpirationDate.HasValue
                    && c.IsActive
                    && c.AccountExpirationDate.Value.Date <= businessNow.Date)
                .Select(c => c.Id)
                .ToListAsync();

            Dictionary<int, int> cutoffByNetwork = await LoadCutoffMinutesByNetworkAsync();
            DateTime now = businessNow;
            result.ExpiredAccountsFound = 0;

            foreach (int clientId in candidateIds)
            {
                try
                {
                    // أعد القراءة فوراً قبل الفصل لتفادي سباق مع تجديد/تسديد موازٍ.
                    Client? client = await _context.Clients
                        .Include(c => c.MikroTikServer)
                        .FirstOrDefaultAsync(c => c.Id == clientId);
                    if (client is null
                        || !client.IsActive
                        || !client.AccountExpirationDate.HasValue)
                    {
                        continue;
                    }

                    int cutoff = cutoffByNetwork.GetValueOrDefault(
                        client.NetworkId ?? 0,
                        SubscriptionCutoff.DefaultMinutes);
                    DateTime deadline = SubscriptionCutoff.ResolveDeadline(
                        client.AccountExpirationDate.Value,
                        cutoff);
                    if (deadline > now)
                    {
                        continue;
                    }

                    result.ExpiredAccountsFound++;

                    if (await _vipPolicy.IsProtectedFromAutoDisableAsync(client, now, deadline))
                    {
                        _logger.LogInformation(
                            "تخطي الفصل التلقائي لمشترك VIP: {UserName} (انتهى في {ExpirationDate})",
                            client.UserName,
                            client.AccountExpirationDate);
                        continue;
                    }

                    if (ClientRenewalMarkers.IsWithinCourtesyAccessWindow(client.LastCourtesyExtensionAt, now))
                    {
                        _logger.LogInformation(
                            "تخطي الفصل التلقائي أثناء التفعيل المجاملاتي: {UserName} (من {CourtesyAt})",
                            client.UserName,
                            client.LastCourtesyExtensionAt);
                        continue;
                    }

                    DateTime expectedExpiration = client.AccountExpirationDate.Value;
                    string userName = client.UserName;
                    int? serverId = client.MikroTikServerId;
                    int? activeServingServerId = client.ActiveServingServerId;
                    string clientName = client.Name;

                    // افصل التتبع ثم حدّث بشرط تفاؤلي: إن تغيّر تاريخ الانتهاء (تجديد) لا نكتب التعطيل.
                    _context.Entry(client).State = EntityState.Detached;

                    if (!string.IsNullOrEmpty(userName))
                    {
                        await DisableExpiredOnPresenceServersAsync(
                            clientId,
                            userName,
                            serverId,
                            activeServingServerId);
                    }

                    int affected = await _context.Clients
                        .Where(c => c.Id == clientId
                            && c.IsActive
                            && c.AccountExpirationDate == expectedExpiration)
                        .ExecuteUpdateAsync(s => s
                            .SetProperty(c => c.IsActive, false)
                            .SetProperty(c => c.ConnectionStatus, "منتهي الصلاحية")
                            .SetProperty(c => c.LastUpdated, AppClock.Now));

                    if (affected == 0)
                    {
                        // تجديد موازٍ فاز على التعطيل — أعد تفعيل MikroTik فوراً.
                        if (!string.IsNullOrEmpty(userName))
                        {
                            await ReenableExpiredOnPresenceServersAsync(
                                clientId,
                                userName,
                                serverId,
                                activeServingServerId);
                        }

                        continue;
                    }

                    result.DisabledInMikroTik += serverId is > 0 && !string.IsNullOrEmpty(userName) ? 1 : 0;

                    result.DisabledAccounts.Add(new()
                    {
                        ClientId = clientId,
                        ClientName = clientName,
                        UserName = userName,
                        ExpirationDate = expectedExpiration
                    });

                    _logger.LogInformation("✅ تم إيقاف حساب منتهي الصلاحية: {UserName} (انتهى في {ExpirationDate})", userName, expectedExpiration.ToString("yyyy/MM/dd"));
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "❌ خطأ في إيقاف حساب منتهي الصلاحية: ClientId={ClientId}", clientId);
                    result.Errors.Add($"خطأ في إيقاف #{clientId}: {ex.Message}");
                    _context.ChangeTracker.Clear();
                }
            }

            result.Success = true;
            result.Message = $"تم التحقق من {result.ExpiredAccountsFound} حساب منتهي الصلاحية وتم إيقاف {result.DisabledAccounts.Count} حساب";

            _logger.LogInformation("✅ انتهى التحقق من الحسابات المنتهية: {Message}", result.Message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ خطأ عام في التحقق من الحسابات المنتهية: {Message}", ex.Message);
            result.Success = false;
            result.Message = $"خطأ في التحقق من الحسابات المنتهية: {ex.Message}";
        }

        return result;
    }

    private async Task<Dictionary<int, int>> LoadCutoffMinutesByNetworkAsync()
    {
        var rows = await _context.Networks.AsNoTracking()
            .Select(n => new { n.Id, n.ParentNetworkId, n.SubscriptionCutoffMinutes })
            .ToListAsync();
        Dictionary<int, (int? ParentId, int Minutes)> byId = rows.ToDictionary(
            r => r.Id,
            r => (r.ParentNetworkId, r.SubscriptionCutoffMinutes));
        Dictionary<int, int> map = new();
        foreach (var row in rows)
        {
            int companyId = row.Id;
            int? parentId = row.ParentNetworkId;
            for (int guard = 0; parentId is int pid && byId.ContainsKey(pid) && guard < 8; guard++)
            {
                companyId = pid;
                parentId = byId[pid].ParentId;
            }

            int minutes = byId.TryGetValue(companyId, out var company)
                ? company.Minutes
                : SubscriptionCutoff.DefaultMinutes;
            map[row.Id] = SubscriptionCutoff.Normalize(minutes);
        }

        return map;
    }

    private static string GenerateUniqueSid() => DateTime.Now.Ticks.ToString()[^10..];
}
