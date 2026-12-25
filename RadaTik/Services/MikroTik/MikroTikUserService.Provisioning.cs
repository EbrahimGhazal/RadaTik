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
    public async Task<BulkAddPppoeUsersResult> AddPPPoEUsersToServerAsync(
        int serverId,
        IReadOnlyList<Client> clients,
        CancellationToken ct = default)
    {
        if (clients == null || clients.Count == 0)
        {
            return BulkAddPppoeUsersResult.Fail("لا توجد حسابات لنسخها.");
        }

        MikroTikServer? server = await _context.MikroTikServers.FirstOrDefaultAsync(s => s.Id == serverId, ct);
        if (server is null)
        {
            return BulkAddPppoeUsersResult.Fail("الخادم غير موجود");
        }

        ITikConnection? connection = null;
        try
        {
            connection = _connection.CreateConnectionWithRetry(server);

            ITikCommand secretsCmd = connection.CreateCommand("/ppp/secret/print");
            HashSet<string> existingNames = secretsCmd.ExecuteList()
                .Select(u => MikroTikApiSupport.GetSafeValue(u, "name"))
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            ITikCommand profileCmd = connection.CreateCommand("/ppp/profile/print");
            HashSet<string> existingProfiles = profileCmd.ExecuteList()
                .Select(p => MikroTikApiSupport.GetSafeValue(p, "name"))
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            int added = 0;
            int skippedExisting = 0;
            int skippedInvalid = 0;
            int failed = 0;
            List<int> placedIds = [];
            List<string> errors = [];

            foreach (Client client in clients)
            {
                ct.ThrowIfCancellationRequested();

                string? userName = client.UserName?.Trim();
                string? password = client.Password;
                string? profileName = ResolveProfileName(client);
                string label = !string.IsNullOrWhiteSpace(client.Name) ? client.Name! : (userName ?? $"#{client.Id}");

                if (string.IsNullOrWhiteSpace(userName) || string.IsNullOrEmpty(password))
                {
                    skippedInvalid++;
                    errors.Add($"{label}: اسم المستخدم أو كلمة المرور غير مكتمل في قاعدة البيانات.");
                    continue;
                }

                if (string.IsNullOrWhiteSpace(profileName))
                {
                    skippedInvalid++;
                    errors.Add($"{label}: لا يوجد بروفايل للحساب.");
                    continue;
                }

                if (!existingProfiles.Contains(profileName))
                {
                    failed++;
                    errors.Add($"{label}: البروفايل «{profileName}» غير موجود في السيرفر.");
                    continue;
                }

                if (existingNames.Contains(userName))
                {
                    skippedExisting++;
                    placedIds.Add(client.Id);
                    continue;
                }

                try
                {
                    ITikCommand addCmd = connection.CreateCommand("/ppp/secret/add");
                    addCmd.AddParameter("name", userName);
                    addCmd.AddParameter("password", MikroTikSecretPassword.RequirePlaintextForRouter(password));
                    addCmd.AddParameter("service", "pppoe");
                    addCmd.AddParameter("profile", profileName);

                    if (!string.IsNullOrWhiteSpace(client.Address))
                    {
                        addCmd.AddParameter("remote-address", client.Address);
                    }

                    if (!string.IsNullOrWhiteSpace(client.Name))
                    {
                        string comment = client.Name.Trim();
                        if (comment.Length > 60)
                        {
                            comment = comment[..60];
                        }

                        addCmd.AddParameter("comment", comment);
                    }

                    if (!client.IsActive)
                    {
                        addCmd.AddParameter("disabled", "yes");
                    }

                    addCmd.ExecuteNonQuery();
                    existingNames.Add(userName);
                    added++;
                    placedIds.Add(client.Id);
                }
                catch (Exception cmdEx) when (cmdEx.Message.Contains("!empty", StringComparison.Ordinal))
                {
                    existingNames.Add(userName);
                    added++;
                    placedIds.Add(client.Id);
                }
                catch (Exception cmdEx)
                {
                    failed++;
                    errors.Add($"{label}: {cmdEx.Message}");
                    _logger.LogWarning(cmdEx, "فشل نسخ الحساب {UserName} إلى السيرفر {ServerId}", userName, serverId);
                }
            }

            return new BulkAddPppoeUsersResult
            {
                Success = true,
                AddedCount = added,
                SkippedExistingCount = skippedExisting,
                SkippedInvalidCount = skippedInvalid,
                FailedCount = failed,
                PlacedClientIds = placedIds,
                Errors = errors,
                Message = $"تمت إضافة {added} حساباً إلى السيرفر."
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "فشل نسخ الحسابات إلى سيرفر MikroTik {ServerId}", serverId);
            return BulkAddPppoeUsersResult.Fail(
                MikroTikErrorFormatter.Format("تعذر الاتصال بالسيرفر أو تنفيذ النسخ", ex.Message));
        }
        finally
        {
            connection?.Dispose();
        }
    }

    private static string? ResolveProfileName(Client client)
    {
        if (!string.IsNullOrWhiteSpace(client.Profile?.Name))
        {
            return client.Profile.Name.Trim();
        }

        return string.IsNullOrWhiteSpace(client.ProfileName) ? null : client.ProfileName.Trim();
    }

    private string EnsurePppProfileName(
        ITikConnection connection,
        Client client,
        string profileName,
        IReadOnlyList<ITikReSentence>? preloadedRows = null)
    {
        IReadOnlyList<ITikReSentence> rows = preloadedRows ?? MikroTikApiSupport.PrintPppProfiles(connection);
        if (rows.Count == 0)
        {
            // قائمة فارغة غالباً خلل قراءة/مزامنة بروتوكول وليست جهازاً بلا بروفايلات.
            _logger.LogWarning(
                "قائمة PPP profiles فارغة عند البحث عن {ProfileName} — إعادة محاولة القراءة",
                profileName);
            rows = MikroTikApiSupport.PrintPppProfiles(connection);
        }

        ITikReSentence? match = MikroTikApiSupport.FindInPrint(rows, profileName);
        if (match is not null)
        {
            return MikroTikApiSupport.ActualName(match) ?? profileName;
        }

        if (rows.Count == 0)
        {
            // لا نحاول /ppp/profile/add فوق اتصال غير متزامن — هذا يسبب Single response sentence expected.
            _logger.LogWarning(
                "تعذر قراءة بروفايلات PPP؛ سيُستخدم الاسم {ProfileName} كما في قاعدة البيانات دون إنشاء",
                profileName);
            return profileName;
        }

        string available = string.Join("، ", rows
            .Select(MikroTikApiSupport.ActualName)
            .Where(name => !string.IsNullOrWhiteSpace(name)));
        _logger.LogWarning(
            "البروفايل {ProfileName} غير ظاهر في قائمة PPP ({Count}): {Available}. سيتم إنشاؤه من قاعدة البيانات.",
            profileName,
            rows.Count,
            string.IsNullOrWhiteSpace(available) ? "(فارغة)" : available);

        CreatePppProfile(connection, client, profileName);

        rows = MikroTikApiSupport.PrintPppProfiles(connection);
        match = MikroTikApiSupport.FindInPrint(rows, profileName);
        if (match is not null)
        {
            return MikroTikApiSupport.ActualName(match) ?? profileName;
        }

        _logger.LogWarning(
            "تعذر التحقق من البروفايل {ProfileName} بعد إنشائه — سيُستخدم الاسم كما في قاعدة البيانات",
            profileName);
        return profileName;
    }

    private void CreatePppProfile(ITikConnection connection, Client client, string profileName)
    {
        ITikCommand addCmd = connection.CreateCommand("/ppp/profile/add");
        addCmd.AddParameter("name", profileName);

        Profile? profile = client.Profile;
        string? rateLimit = BuildRateLimit(profile, profileName);
        if (!string.IsNullOrWhiteSpace(rateLimit))
        {
            addCmd.AddParameter("rate-limit", rateLimit);
        }

        if (!string.IsNullOrWhiteSpace(profile?.MikroTikLocalAddress))
        {
            addCmd.AddParameter("local-address", profile.MikroTikLocalAddress);
        }

        if (!string.IsNullOrWhiteSpace(profile?.MikroTikRemoteAddress))
        {
            addCmd.AddParameter("remote-address", profile.MikroTikRemoteAddress);
        }

        addCmd.AddParameter("only-one", profile is null || profile.MikroTikOnlyOne ? "yes" : "no");

        try
        {
            addCmd.ExecuteNonQuery();
            _logger.LogInformation("تم إنشاء بروفايل PPP {ProfileName} على المايكروتك", profileName);
        }
        catch (Exception ex) when (
            MikroTikApiSupport.IsEmptyResponse(ex)
            || MikroTikApiSupport.IsAlreadyExistsMessage(ex)
            || MikroTikApiSupport.IsUnexpectedResponse(ex))
        {
            _logger.LogInformation(
                ex,
                "البروفايل {ProfileName} موجود مسبقاً أو أرجع الجهاز رداً غير متوقع — يُتابع الاستخدام",
                profileName);
        }
    }

    private static string? BuildRateLimit(Profile? profile, string profileName)
    {
        if (!string.IsNullOrWhiteSpace(profile?.MikroTikRateLimit))
        {
            return profile.MikroTikRateLimit.Trim();
        }

        if (profile is { DownloadSpeed: > 0 })
        {
            string download = FormatMikroTikSpeed(profile.DownloadSpeed, profile.DownloadSpeedUnit);
            string upload = profile.UploadSpeed is > 0
                ? FormatMikroTikSpeed(profile.UploadSpeed.Value, profile.UploadSpeedUnit ?? profile.DownloadSpeedUnit)
                : download;
            return $"{download}/{upload}";
        }

        decimal? mbps = MikroTikApiSupport.ParseSpeedMbps(profileName);
        if (mbps is null or <= 0)
        {
            return null;
        }

        string formatted = mbps.Value.ToString("0.##", CultureInfo.InvariantCulture) + "M";
        return $"{formatted}/{formatted}";
    }

    private static string FormatMikroTikSpeed(int value, SpeedUnit unit) => unit switch
    {
        SpeedUnit.Kbps => $"{value}k",
        SpeedUnit.Gbps => $"{value}G",
        _ => $"{value}M"
    };

    private static void ApplySecretSet(
        ITikConnection connection,
        ITikReSentence existingUser,
        Client client,
        string mikrotikProfileName,
        bool updatePassword = true)
    {
        string userId = MikroTikApiSupport.GetSafeValue(existingUser, ".id");
        ITikCommand updateCmd = connection.CreateCommand("/ppp/secret/set");
        updateCmd.AddParameter(".id", userId);
        string currentName = MikroTikApiSupport.GetSafeValue(existingUser, "name");
        if (!string.IsNullOrWhiteSpace(client.UserName)
            && !MikroTikApiSupport.SecretNamesEqual(currentName, client.UserName))
        {
            updateCmd.AddParameter("name", client.UserName.Trim());
        }

        if (updatePassword)
        {
            string? plainPassword = MikroTikSecretPassword.TryPlaintextForRouter(client.Password);
            if (!string.IsNullOrEmpty(plainPassword))
            {
                updateCmd.AddParameter("password", plainPassword);
            }
            else if (!string.IsNullOrWhiteSpace(client.Password))
            {
                throw new InvalidOperationException(
                    "تعذر تجهيز كلمة مرور المشترك كنص صالح للراوتر. لن تُكتب قيمة مشفّرة أو مخفية على MikroTik.");
            }
        }

        updateCmd.AddParameter("profile", mikrotikProfileName);
        updateCmd.AddParameter("disabled", client.IsActive ? "no" : "yes");
        if (!string.IsNullOrEmpty(client.Address))
        {
            updateCmd.AddParameter("remote-address", client.Address);
        }

        try
        {
            updateCmd.ExecuteNonQuery();
        }
        catch (Exception cmdEx) when (MikroTikApiSupport.IsEmptyResponse(cmdEx))
        {
        }
    }

    private static ITikReSentence? FindDriftedSecret(ITikConnection connection, string? userName)
    {
        if (string.IsNullOrWhiteSpace(userName))
        {
            return null;
        }

        ITikCommand printCmd = connection.CreateCommand("/ppp/secret/print");
        return MikroTikApiSupport.FindUniqueSecretIgnoreCase(printCmd.ExecuteList(), userName);
    }

    /// <summary>
    /// تحديث مستخدم في المايكروتك
    /// </summary>
    public async Task<bool> UpdatePPPoEUser(Client client)
    {
        _logger.LogInformation("🔍 بدء تحديث مستخدم في المايكروتك: {UserName}", client.UserName);

        if (client.MikroTikServerId is null)
        {
            throw new InvalidOperationException("لم يتم تحديد خادم المايكروتك للعميل");
        }

        MikroTikServer? server = await _context.MikroTikServers.FindAsync(client.MikroTikServerId);
        if (server is null)
        {
            throw new InvalidOperationException("الخادم غير موجود");
        }

        try
        {
            using ITikConnection connection = _connection.CreateConnectionWithRetry(
                server,
                maxRetries: MikroTikConnectionSupport.InteractiveConnectRetries,
                tcpTimeoutMs: MikroTikConnectionSupport.InteractiveConnectTimeoutMs);
            _logger.LogInformation("✅ تم إنشاء الاتصال بالخادم");

            string? profileName = ResolveProfileName(client);
            if (string.IsNullOrEmpty(profileName))
            {
                throw new InvalidOperationException("لم يتم تحديد بروفايل للعميل");
            }

            ITikReSentence? targetUser = MikroTikApiSupport.FindByName(
                connection,
                "/ppp/secret/print",
                client.UserName ?? string.Empty);
            if (targetUser is null)
            {
                targetUser = FindDriftedSecret(connection, client.UserName);
            }

            if (targetUser is null)
            {
                _logger.LogWarning("⚠️ المستخدم {UserName} غير موجود في المايكروتك — ستتم إضافته", client.UserName);
                await AddPPPoEUser(client, CancellationToken.None);
                return true;
            }

            string mikrotikProfileName = EnsurePppProfileName(connection, client, profileName);
            ApplySecretSet(connection, targetUser, client, mikrotikProfileName);

            _logger.LogInformation("✅ تم تحديث المستخدم {UserName} في المايكروتك بنجاح", client.UserName);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ خطأ في تحديث المستخدم في المايكروتك: {Message}", ex.Message);
            throw;
        }
    }

    /// <summary>
    /// تحديث مستخدم في المايكروتك مع دعم تغيير اسم المستخدم.
    /// </summary>
    public async Task<bool> UpdatePPPoEUserWithOriginalUsername(Client client, string originalUsername)
    {
        _logger.LogInformation("🔍 بدء تحديث مستخدم مع تغيير اسم المستخدم: {OriginalUsername} -> {UserName}", originalUsername, client.UserName);

        if (client.MikroTikServerId is null)
        {
            throw new InvalidOperationException("لم يتم تحديد خادم المايكروتك للعميل");
        }

        if (string.IsNullOrWhiteSpace(originalUsername))
        {
            throw new InvalidOperationException("اسم المستخدم الحالي على المايكروتك غير صالح");
        }

        MikroTikServer? server = await _context.MikroTikServers.FindAsync(client.MikroTikServerId);
        if (server is null)
        {
            throw new InvalidOperationException("الخادم غير موجود");
        }

        try
        {
            using ITikConnection connection = _connection.CreateConnectionWithRetry(
                server,
                maxRetries: MikroTikConnectionSupport.InteractiveConnectRetries,
                tcpTimeoutMs: MikroTikConnectionSupport.InteractiveConnectTimeoutMs);
            {
                ITikCommand findCmd = connection.CreateCommand("/ppp/secret/print");
                IEnumerable<ITikReSentence> allUsers = findCmd.ExecuteList();
                List<ITikReSentence> secrets = allUsers.ToList();
                ITikReSentence? targetUser = secrets.FirstOrDefault(u =>
                    MikroTikApiSupport.SecretNamesEqual(MikroTikApiSupport.GetSafeValue(u, "name"), originalUsername));
                targetUser ??= MikroTikApiSupport.FindUniqueSecretIgnoreCase(secrets, originalUsername);

                if (targetUser is null)
                {
                    throw new InvalidOperationException($"المستخدم {originalUsername} غير موجود في الخادم");
                }

                string newUserName = (client.UserName ?? string.Empty).Trim();
                string currentName = MikroTikApiSupport.GetSafeValue(targetUser, "name");
                if (!MikroTikApiSupport.SecretNamesEqual(currentName, newUserName))
                {
                    ITikReSentence? duplicate = secrets.FirstOrDefault(u =>
                        MikroTikApiSupport.SecretNamesEqual(MikroTikApiSupport.GetSafeValue(u, "name"), newUserName));
                    if (duplicate is not null
                        && !string.Equals(
                            MikroTikApiSupport.GetSafeValue(duplicate, ".id"),
                            MikroTikApiSupport.GetSafeValue(targetUser, ".id"),
                            StringComparison.Ordinal))
                    {
                        throw new InvalidOperationException($"المستخدم {newUserName} موجود مسبقاً في الخادم");
                    }
                }

                string userId = MikroTikApiSupport.GetSafeValue(targetUser, ".id");

                string? profileName = ResolveProfileName(client);
                if (string.IsNullOrEmpty(profileName))
                {
                    throw new InvalidOperationException("لم يتم تحديد بروفايل للعميل");
                }

                string mikrotikProfileName = EnsurePppProfileName(connection, client, profileName);

                ITikCommand updateCmd = connection.CreateCommand("/ppp/secret/set");
                updateCmd.AddParameter(".id", userId);
                updateCmd.AddParameter("name", newUserName);
                updateCmd.AddParameter("profile", mikrotikProfileName);
                updateCmd.AddParameter("disabled", client.IsActive ? "no" : "yes");

                string? plainPassword = MikroTikSecretPassword.TryPlaintextForRouter(client.Password);
                if (!string.IsNullOrEmpty(plainPassword))
                {
                    updateCmd.AddParameter("password", plainPassword);
                }
                else if (!string.IsNullOrWhiteSpace(client.Password))
                {
                    throw new InvalidOperationException(
                        "تعذر تجهيز كلمة مرور المشترك كنص صالح للراوتر. لن تُكتب قيمة مشفّرة أو مخفية على MikroTik.");
                }

                if (!string.IsNullOrEmpty(client.Address))
                {
                    updateCmd.AddParameter("remote-address", client.Address);
                }

                updateCmd.ExecuteNonQuery();
                _logger.LogInformation("✅ تم تحديث المستخدم {OriginalUsername} إلى {NewUserName} بنجاح", originalUsername, newUserName);
                return true;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ خطأ في تحديث المستخدم مع تغيير الاسم: {Message}", ex.Message);
            throw;
        }
    }

    /// <summary>
    /// حذف مستخدم من المايكروتك
    /// </summary>
}
