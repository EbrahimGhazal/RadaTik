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

public sealed partial class MikroTikUserService(
    ApplicationDbContext context,
    ILogger<MikroTikUserService> logger,
    IMikroTikProfilesService profiles,
    MikroTikConnectionSupport connection,
    IClientVipPolicyService vipPolicy) : IMikroTikPppoeUserService
{
    private readonly ApplicationDbContext _context = context;
    private readonly ILogger<MikroTikUserService> _logger = logger;
    private readonly IMikroTikProfilesService _profiles = profiles;
    private readonly MikroTikConnectionSupport _connection = connection;
    private readonly IClientVipPolicyService _vipPolicy = vipPolicy;

    /// <summary>
    /// تحديث بيانات مستخدم من صفحة AllUsers
    /// </summary>
    public async Task<bool> UpdateUserFromAllUsers(EditMikroTikUserViewModel model)
    {
        _logger.LogInformation("🔍 بدء تحديث بيانات مستخدم من AllUsers: {UserName}", model.UserName);

        try
        {
            MikroTikServer? server = await _context.MikroTikServers.FindAsync(model.MikroTikServerId);
            if (server is null)
            {
                throw new InvalidOperationException("الخادم غير موجود");
            }

            if (!string.IsNullOrEmpty(model.ProfileName))
            {
                bool profileExists = await _profiles.CheckProfileExistsInMikroTik(model.MikroTikServerId, model.ProfileName);
                if (!profileExists)
                {
                    throw new InvalidOperationException($"البروفايل '{model.ProfileName}' غير موجود في السيرفر");
                }
            }

            Client? clientInDb = await _context.Clients
                .FirstOrDefaultAsync(c => c.UserName == model.UserName && c.MikroTikServerId == model.MikroTikServerId);

            if (clientInDb is null && !model.IsInDatabase)
            {
                Profile? profile = await _context.Profiles
                    .FirstOrDefaultAsync(p => p.Name == model.ProfileName && p.MikroTikServerId == model.MikroTikServerId);

                if (profile is null)
                {
                    throw new InvalidOperationException($"البروفايل '{model.ProfileName}' غير موجود في قاعدة البيانات");
                }

                clientInDb = new()
                {
                    UserName = model.UserName,
                    Name = model.Name,
                    PhoneNumber = model.PhoneNumber,
                    ProfileId = profile.Id,
                    ProfileName = model.ProfileName,
                    IsActive = model.IsActive,
                    ReceiverId = model.ReceiverId,
                    MikroTikServerId = model.MikroTikServerId,
                    CreatedDate = DateTime.Now,
                    LastUpdated = DateTime.Now,
                    ConnectionStatus = model.IsActive ? "مفعل" : "معطل",
                    Password = MikroTikApiSupport.GenerateDefaultPassword(),
                    SID = model.SID ?? GenerateUniqueSid(),
                    Address = model.Address,
                    Service = model.Service ?? "pppoe",
                    AccountExpirationDate = model.AccountExpirationDate ?? DateTime.Now.AddMonths(1),
                };

                _context.Clients.Add(clientInDb);
                await _context.SaveChangesAsync();
                _logger.LogInformation("✅ تم إنشاء عميل جديد في قاعدة البيانات: {UserName}", model.UserName);
            }
            else if (clientInDb is not null)
            {
                if (!string.IsNullOrEmpty(model.ProfileName) && clientInDb.ProfileName != model.ProfileName)
                {
                    Profile? profile = await _context.Profiles
                        .FirstOrDefaultAsync(p => p.Name == model.ProfileName && p.MikroTikServerId == model.MikroTikServerId);

                    if (profile is not null)
                    {
                        clientInDb.ProfileId = profile.Id;
                    }
                }

                clientInDb.Name = model.Name;
                clientInDb.PhoneNumber = model.PhoneNumber;
                clientInDb.ProfileName = model.ProfileName;
                clientInDb.IsActive = model.IsActive;
                clientInDb.ReceiverId = model.ReceiverId;
                clientInDb.LastUpdated = DateTime.Now;
                clientInDb.ConnectionStatus = model.IsActive ? "مفعل" : "معطل";

                if (model.AccountExpirationDate is not null)
                {
                    clientInDb.AccountExpirationDate = model.AccountExpirationDate;
                }

                if (!string.IsNullOrEmpty(model.Address))
                {
                    clientInDb.Address = model.Address;
                }
                else
                {
                    clientInDb.Address = null;
                }

                if (!string.IsNullOrEmpty(model.Service))
                {
                    clientInDb.Service = model.Service;
                }
                else
                {
                    clientInDb.Service = "pppoe";
                }

                if (!string.IsNullOrEmpty(model.SID))
                {
                    clientInDb.SID = model.SID;
                }

                _context.Clients.Update(clientInDb);
                await _context.SaveChangesAsync();
                _logger.LogInformation("✅ تم تحديث العميل في قاعدة البيانات: {UserName}", model.UserName);
            }

            bool mikrotikResult = await UpdateMikroTikUserProfile(model);
            if (!mikrotikResult)
            {
                throw new InvalidOperationException("فشل تحديث المستخدم في المايكروتك");
            }

            _logger.LogInformation("✅ تم تحديث بيانات المستخدم {UserName} بنجاح في كلا النظامين", model.UserName);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ خطأ في تحديث بيانات المستخدم {UserName}: {Message}", model.UserName, ex.Message);
            throw;
        }
    }

    /// <summary>
    /// تحديث بروفايل مستخدم في المايكروتك
    /// </summary>
    public async Task<bool> UpdateMikroTikUserProfile(EditMikroTikUserViewModel model)
    {
        _logger.LogInformation("🔍 بدء تحديث مستخدم في المايكروتك: {UserName}", model.UserName);

        MikroTikServer? server = await _context.MikroTikServers.FindAsync(model.MikroTikServerId);
        if (server is null)
        {
            throw new InvalidOperationException("الخادم غير موجود");
        }

        ITikConnection? connection = null;

        try
        {
            connection = _connection.CreateConnectionWithRetry(server);

            _logger.LogInformation("✅ تم إنشاء الاتصال بالخادم");

            ITikCommand findCmd = connection.CreateCommand("/ppp/secret/print");
            IEnumerable<ITikReSentence> users = findCmd.ExecuteList();
            ITikReSentence? targetUser = users.FirstOrDefault(u => MikroTikApiSupport.GetSafeValue(u, "name") == model.UserName);

            if (targetUser is null)
            {
                throw new InvalidOperationException($"المستخدم {model.UserName} غير موجود في المايكروتك");
            }

            string userId = MikroTikApiSupport.GetSafeValue(targetUser, ".id");

            ITikCommand updateCmd = connection.CreateCommand("/ppp/secret/set");
            updateCmd.AddParameter(".id", userId);

            if (!string.IsNullOrEmpty(model.ProfileName))
            {
                updateCmd.AddParameter("profile", model.ProfileName);
            }

            if (!string.IsNullOrEmpty(model.Address))
            {
                updateCmd.AddParameter("remote-address", model.Address);
            }

            updateCmd.AddParameter("disabled", model.IsActive ? "no" : "yes");
            updateCmd.ExecuteNonQuery();

            _logger.LogInformation("✅ تم تحديث المستخدم {UserName} في المايكروتك بنجاح", model.UserName);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ خطأ في تحديث المستخدم في المايكروتك: {Message}", ex.Message);
            throw;
        }
        finally
        {
            connection?.Dispose();
        }
    }

    /// <summary>
    /// التحقق من وجود بروفايل محدد في سيرفر MikroTik
    /// </summary>
    public async Task<bool> CheckProfileExistsInServer(int serverId, string profileName)
    {
        try
        {
            List<string> profiles = await _profiles.GetProfileNamesFromMikroTik(serverId);
            return profiles.Contains(profileName);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ خطأ في التحقق من وجود البروفايل: {Message}", ex.Message);
            return false;
        }
    }

    /// <summary>
    /// جلب جميع المستخدمين مع بياناتهم الكاملة
    /// </summary>
    public async Task<List<EditMikroTikUserViewModel>> GetAllUsersWithDetails(int serverId)
    {
        _logger.LogInformation("🔍 بدء جلب جميع المستخدمين مع التفاصيل للخادم {ServerId}", serverId);

        List<EditMikroTikUserViewModel> result = [];
        MikroTikServer? server = await _context.MikroTikServers.FindAsync(serverId);
        if (server is null)
        {
            throw new InvalidOperationException("الخادم غير موجود");
        }

        try
        {
            using ITikConnection connection = _connection.CreateConnectionWithRetry(server);
            {
                ITikCommand secretCmd = connection.CreateCommand("/ppp/secret/print");
                IEnumerable<ITikReSentence> secretRows = secretCmd.ExecuteList();

                foreach (ITikReSentence? row in secretRows)
                {
                    string username = MikroTikApiSupport.GetSafeValue(row, "name");
                    Client? clientInDb = await _context.Clients
                        .FirstOrDefaultAsync(c => c.UserName == username && c.MikroTikServerId == serverId);

                    EditMikroTikUserViewModel userViewModel = new()
                    {
                        UserName = username,
                        Password = MikroTikSecretPassword.ReadFromRouter(MikroTikApiSupport.GetSafeValue(row, "password")),
                        MikroTikServerId = serverId,
                        Service = MikroTikApiSupport.GetSafeValue(row, "service"),
                        Address = MikroTikApiSupport.GetSafeValue(row, "remote-address"),
                        ProfileName = MikroTikApiSupport.GetSafeValue(row, "profile"),
                        ConnectionStatus = MikroTikApiSupport.GetSafeValue(row, "disabled") == "true" ? "معطل" : "مفعل",
                        IsActive = MikroTikApiSupport.GetSafeValue(row, "disabled") != "true",
                        IsInDatabase = clientInDb is not null
                    };

                    if (clientInDb is not null)
                    {
                        userViewModel.ClientId = clientInDb.Id;
                        userViewModel.Name = clientInDb.Name ?? string.Empty;
                        userViewModel.PhoneNumber = clientInDb.PhoneNumber;
                        userViewModel.SID = clientInDb.SID;
                        userViewModel.ReceiverId = clientInDb.ReceiverId;
                        userViewModel.ProfileName = clientInDb.ProfileName ?? userViewModel.ProfileName;
                        userViewModel.IsActive = clientInDb.IsActive;
                        userViewModel.AccountExpirationDate = clientInDb.AccountExpirationDate;
                    }

                    result.Add(userViewModel);
                }

                _logger.LogInformation("✅ تم جلب {Count} مستخدم مع تفاصيلهم", result.Count);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ خطأ في جلب بيانات المستخدمين: {Message}", ex.Message);
            throw;
        }

        return result;
    }

    /// <summary>
    /// فحص وجود مستخدم في المايكروتك
    /// </summary>
    public async Task<bool> CheckUserExists(string username, int serverId)
    {
        _logger.LogInformation("🔍 فحص وجود مستخدم في المايكروتك: {Username}", username);

        MikroTikServer? server = await _context.MikroTikServers.FindAsync(serverId);
        if (server is null)
        {
            throw new InvalidOperationException("الخادم غير موجود");
        }

        try
        {
            using ITikConnection connection = _connection.CreateConnectionWithRetry(server);
            return MikroTikApiSupport.FindByName(connection, "/ppp/secret/print", username) is not null;
        }
        catch (Exception ex) when (MikroTikApiSupport.IsEmptyResponse(ex))
        {
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ خطأ في فحص وجود المستخدم: {Message}", ex.Message);
            throw;
        }
    }

    /// <summary>
    /// إضافة مستخدم جديد في المايكروتك (عمل tik4net متزامن يُنفَّذ خارج خيط الطلب مع سقف زمني).
    /// </summary>
    public Task<bool> AddPPPoEUser(Client client) =>
        AddPPPoEUser(client, CancellationToken.None);

    public async Task<bool> AddPPPoEUser(Client client, CancellationToken ct)
    {
        _logger.LogInformation("🔍 بدء إضافة مستخدم في المايكروتك: {UserName}", client.UserName);

        if (client.MikroTikServerId is null)
        {
            throw new InvalidOperationException("لم يتم تحديد خادم المايكروتك للعميل");
        }

        MikroTikServer? server = await _context.MikroTikServers.FindAsync([client.MikroTikServerId], ct);
        if (server is null)
        {
            throw new InvalidOperationException("الخادم غير موجود");
        }

        try
        {
            // tik4net متزامن؛ تشغيله على ThreadPool + WaitAsync يمنع تعليق خيط الطلب حتى 502.
            return await Task.Run(() => AddPPPoEUserBlocking(client, server), ct)
                .WaitAsync(
                    TimeSpan.FromMilliseconds(MikroTikConnectionSupport.InteractiveProvisionDeadlineMs),
                    ct);
        }
        catch (TimeoutException ex)
        {
            _logger.LogWarning(
                ex,
                "انتهت مهلة إضافة {UserName} على MikroTik خلال {DeadlineMs}ms",
                client.UserName,
                MikroTikConnectionSupport.InteractiveProvisionDeadlineMs);
            throw new InvalidOperationException(
                "انتهت مهلة الاتصال بسيرفر MikroTik أثناء إضافة المشترك. تحقق من الشبكة/الراوتر ثم أعد المحاولة.",
                ex);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException ex)
        {
            _logger.LogWarning(ex, "أُلغيت إضافة {UserName} على MikroTik (مهلة/إلغاء)", client.UserName);
            throw new InvalidOperationException(
                "انتهت مهلة الاتصال بسيرفر MikroTik أثناء إضافة المشترك. تحقق من الشبكة/الراوتر ثم أعد المحاولة.",
                ex);
        }
    }

    private bool AddPPPoEUserBlocking(Client client, MikroTikServer server)
    {
        ITikConnection? connection = null;

        try
        {
            // بدون /system/resource/print: أمر الفحص يطيل الإضافة دون فائدة عملية هنا.
            connection = _connection.CreateConnectionWithRetry(
                server,
                maxRetries: MikroTikConnectionSupport.DefaultConnectRetries,
                verifyWithResourcePrint: false);
            _logger.LogInformation("✅ تم إنشاء الاتصال بالخادم");

            if (string.IsNullOrWhiteSpace(client.UserName))
            {
                throw new InvalidOperationException("اسم المستخدم مطلوب لإضافته على المايكروتك");
            }

            ITikReSentence? existingUser = MikroTikApiSupport.FindByName(
                connection,
                "/ppp/secret/print",
                client.UserName);

            string? profileName = ResolveProfileName(client);
            if (string.IsNullOrEmpty(profileName))
            {
                throw new InvalidOperationException("لم يتم تحديد بروفايل للعميل");
            }

            // بعد ?name=!empty قد تبقى قناة API غير متزامنة فتعود قائمة البروفايلات فارغة.
            IReadOnlyList<ITikReSentence> profileRows = MikroTikApiSupport.PrintPppProfiles(connection);
            if (profileRows.Count == 0)
            {
                _logger.LogWarning(
                    "قائمة PPP فارغة بعد فحص المستخدم — إعادة فتح الاتصال بالخادم {Host}",
                    server.Host);
                connection.Dispose();
                connection = _connection.CreateConnectionWithRetry(
                    server,
                    maxRetries: MikroTikConnectionSupport.DefaultConnectRetries,
                    verifyWithResourcePrint: false);
                existingUser = MikroTikApiSupport.FindByName(
                    connection,
                    "/ppp/secret/print",
                    client.UserName);
                profileRows = MikroTikApiSupport.PrintPppProfiles(connection);
            }

            string mikrotikProfileName = EnsurePppProfileName(connection, client, profileName, profileRows);
            client.ProfileName = mikrotikProfileName;

            if (existingUser is not null)
            {
                // الحساب موجود على الراوتر: لا نعيد كتابة كلمة السر. الاستيراد أو القيمة المشفّرة في التطبيق
                // كانت تستبدل سر المشترك وتفصل الجلسة.
                ApplySecretSet(connection, existingUser, client, mikrotikProfileName, updatePassword: false);
                _logger.LogInformation(
                    "المستخدم {UserName} موجود مسبقاً — تم تحديث البروفايل دون تغيير كلمة المرور على الراوتر",
                    client.UserName);
                return true;
            }

            try
            {
                ITikCommand addCmd = connection.CreateCommand("/ppp/secret/add");
                addCmd.AddParameter("name", client.UserName);
                addCmd.AddParameter("password", MikroTikSecretPassword.RequirePlaintextForRouter(client.Password));
                addCmd.AddParameter("service", "pppoe");
                addCmd.AddParameter("profile", mikrotikProfileName);

                if (!string.IsNullOrEmpty(client.Address))
                {
                    addCmd.AddParameter("remote-address", client.Address);
                }

                if (!client.IsActive)
                {
                    addCmd.AddParameter("disabled", "yes");
                }

                addCmd.ExecuteNonQuery();
                _logger.LogInformation("✅ تم إضافة المستخدم {UserName} في المايكروتك بنجاح", client.UserName);
            }
            catch (Exception cmdEx) when (
                MikroTikApiSupport.IsEmptyResponse(cmdEx)
                || MikroTikApiSupport.IsAlreadyExistsMessage(cmdEx)
                || MikroTikApiSupport.IsUnexpectedResponse(cmdEx))
            {
                _logger.LogWarning(
                    cmdEx,
                    "تعذر تأكيد أمر الإضافة للمستخدم {UserName}، سيتم التحقق بالاسم فقط",
                    client.UserName);
            }

            ITikReSentence? verifyUser = MikroTikApiSupport.FindByName(
                connection,
                "/ppp/secret/print",
                client.UserName);
            if (verifyUser is null)
            {
                _logger.LogWarning("⚠️ فشل التحقق من إضافة المستخدم في المايكروتك، لكن قد تكون العملية ناجحة");
            }
            else
            {
                _logger.LogInformation("✅ تم التحقق من إضافة المستخدم {UserName} بنجاح", client.UserName);
            }

            return true;
        }
        catch (Exception ex) when (MikroTikApiSupport.IsEmptyResponse(ex) || MikroTikApiSupport.IsUnexpectedResponse(ex))
        {
            _logger.LogWarning(ex, "رد غير متوقع أثناء إضافة {UserName} — يُعاد التحقق بالاسم", client.UserName);
            ITikReSentence? verifyUser = connection is null
                ? null
                : MikroTikApiSupport.FindByName(connection, "/ppp/secret/print", client.UserName ?? string.Empty);
            if (verifyUser is not null)
            {
                return true;
            }

            throw new InvalidOperationException("خطأ في إضافة المستخدم في المايكروتك", ex);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ خطأ في إضافة المستخدم في المايكروتك: {Message}", ex.Message);
            throw new InvalidOperationException("خطأ في إضافة المستخدم في المايكروتك", ex);
        }
        finally
        {
            connection?.Dispose();
        }
    }

}
