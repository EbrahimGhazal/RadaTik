using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services.Notifications;

namespace RadaTik.Services.JoinRequests;

public sealed class JoinRequestNotificationDecisionService(
    ApplicationDbContext context,
    UserManager<ApplicationUser> userManager,
    ISystemAdminPricingReadinessService pricingReadiness,
    ILogger<JoinRequestNotificationDecisionService> logger) : IJoinRequestNotificationDecisionService
{
    public async Task<NotificationAcceptRejectCapabilities> ResolveAsync(
        UserNotification notification,
        ApplicationUser? currentUser,
        ClaimsPrincipal principal,
        CancellationToken ct = default)
    {
        IReadOnlyDictionary<int, NotificationAcceptRejectCapabilities> many =
            await ResolveManyAsync([notification], currentUser, principal, ct);
        return many.TryGetValue(notification.Id, out NotificationAcceptRejectCapabilities? caps)
            ? caps
            : Denied();
    }

    public async Task<IReadOnlyDictionary<int, NotificationAcceptRejectCapabilities>> ResolveManyAsync(
        IReadOnlyList<UserNotification> notifications,
        ApplicationUser? currentUser,
        ClaimsPrincipal principal,
        CancellationToken ct = default)
    {
        Dictionary<int, NotificationAcceptRejectCapabilities> result = new();
        List<(UserNotification Notification, int RequestId)> keyed = [];
        foreach (UserNotification notification in notifications)
        {
            if (!IsJoinNotification(notification.Type))
            {
                result[notification.Id] = Denied();
                continue;
            }

            int? requestId = NotificationInbox.TryParseEntityId(notification.Key);
            if (requestId is not int id)
            {
                result[notification.Id] = Denied();
                continue;
            }

            keyed.Add((notification, id));
        }

        if (keyed.Count == 0)
        {
            return result;
        }

        int[] requestIds = keyed.Select(item => item.RequestId).Distinct().ToArray();
        Dictionary<int, JoinRequest> requests = await context.JoinRequests
            .AsNoTracking()
            .Where(r => requestIds.Contains(r.Id))
            .ToDictionaryAsync(r => r.Id, ct);
        ApplicationUser? actor = currentUser ?? await ResolveUserAsync(principal);
        HashSet<int> accessibleNetworkIds = await LoadAccessibleNetworkIdsAsync(actor, principal, ct);

        foreach ((UserNotification notification, int requestId) in keyed)
        {
            if (!requests.TryGetValue(requestId, out JoinRequest? request) ||
                !CanDecide(request, principal, accessibleNetworkIds) ||
                !IsActionable(request.Status) ||
                !MatchesNotificationType(notification.Type, request.RequestType))
            {
                result[notification.Id] = Denied();
                continue;
            }

            result[notification.Id] = Allowed(request);
        }

        return result;
    }

    public Task<NotificationRequestDecisionResult> AcceptAsync(
        UserNotification notification,
        ApplicationUser currentUser,
        ClaimsPrincipal principal,
        string? notes,
        CancellationToken ct = default) =>
        DecideAsync(notification, currentUser, principal, notes, approve: true, ct);

    public Task<NotificationRequestDecisionResult> RejectAsync(
        UserNotification notification,
        ApplicationUser currentUser,
        ClaimsPrincipal principal,
        string? notes,
        CancellationToken ct = default) =>
        DecideAsync(notification, currentUser, principal, notes, approve: false, ct);

    private async Task<NotificationRequestDecisionResult> DecideAsync(
        UserNotification notification,
        ApplicationUser currentUser,
        ClaimsPrincipal principal,
        string? notes,
        bool approve,
        CancellationToken ct)
    {
        if (!IsJoinNotification(notification.Type))
        {
            return NotificationRequestDecisionResult.Error("لا يمكن معالجة هذا النوع من التنبيهات من هنا.");
        }

        int? requestId = NotificationInbox.TryParseEntityId(notification.Key);
        if (requestId is not int id)
        {
            return NotificationRequestDecisionResult.Error("تعذّر تحديد رقم طلب الانضمام المرتبط بالتنبيه.");
        }

        JoinRequest? request = await context.JoinRequests.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (request == null)
        {
            return NotificationRequestDecisionResult.Error("طلب الانضمام غير موجود.");
        }

        HashSet<int> accessibleNetworkIds = await LoadAccessibleNetworkIdsAsync(currentUser, principal, ct);
        if (!CanDecide(request, principal, accessibleNetworkIds) ||
            !MatchesNotificationType(notification.Type, request.RequestType))
        {
            return NotificationRequestDecisionResult.Error("ليست لديك صلاحية معالجة طلب الانضمام هذا.");
        }

        if (!IsActionable(request.Status))
        {
            return NotificationRequestDecisionResult.Error("لا يمكن معالجة طلب انضمام غير معلّق.");
        }

        if (!approve)
        {
            request.Status = JoinRequestStatus.Rejected;
            request.AdminNotes = string.IsNullOrWhiteSpace(notes) ? request.AdminNotes : notes.Trim();
            request.UpdatedDate = DateTime.UtcNow;
            request.ProcessedByUserId = currentUser.Id;
            request.ProcessedDate = DateTime.UtcNow;
            await MarkNotificationReadAsync(notification, ct);
            await context.SaveChangesAsync(ct);
            return NotificationRequestDecisionResult.Success("تم رفض طلب الانضمام.");
        }

        if (request.RequestType is JoinRequestType.Client or JoinRequestType.Employee)
        {
            request.Status = JoinRequestStatus.Approved;
            request.AdminNotes = string.IsNullOrWhiteSpace(notes)
                ? "تم قبول طلب الانضمام من صندوق التنبيهات."
                : notes.Trim();
            request.UpdatedDate = DateTime.UtcNow;
            request.ProcessedByUserId = currentUser.Id;
            request.ProcessedDate = DateTime.UtcNow;
            await MarkNotificationReadAsync(notification, ct);
            await context.SaveChangesAsync(ct);
            return NotificationRequestDecisionResult.Success("تم قبول طلب الانضمام.");
        }

        SystemAdminPricingReadiness pricing = await pricingReadiness.EvaluateAsync(ct);
        if (!pricing.IsComplete)
        {
            return NotificationRequestDecisionResult.Error(
                "لا يمكن قبول طلبات الانضمام قبل إكمال تهيئة أسعار الخدمات من كتالوج الخدمات.");
        }

        try
        {
            string? generatedTempPassword = request.RequestType == JoinRequestType.NetworkAdministrator
                ? await ApproveNetworkAdminRequestAsync(request, currentUser, notes, ct)
                : await ApproveCollectionPointRequestAsync(request, currentUser, ct);
            await MarkNotificationReadAsync(notification, ct);
            await context.SaveChangesAsync(ct);

            string success = request.RequestType == JoinRequestType.NetworkAdministrator
                ? "تم قبول الطلب وإنشاء حساب مدير الشركة بنجاح."
                : "تم قبول الطلب وإنشاء حساب نقطة التحصيل بنجاح.";
            if (!string.IsNullOrWhiteSpace(generatedTempPassword))
            {
                return new NotificationRequestDecisionResult
                {
                    SuccessMessage = success,
                    InfoMessage = $"تم إنشاء كلمة مرور مؤقتة: {generatedTempPassword}. شاركها مع مقدم الطلب عبر قناة آمنة."
                };
            }

            return NotificationRequestDecisionResult.Success(success);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "خطأ في قبول طلب الانضمام #{RequestId} من صندوق التنبيهات", request.Id);
            return NotificationRequestDecisionResult.Error(ex.Message);
        }
    }

    private async Task<string?> ApproveNetworkAdminRequestAsync(
        JoinRequest request,
        ApplicationUser currentUser,
        string? adminNotesFromForm,
        CancellationToken ct)
    {
        string requestedUserName = ExtractValue(request.Notes, "اسم المستخدم المطلوب:", "اسم المستخدم:");
        if (string.IsNullOrWhiteSpace(requestedUserName))
        {
            requestedUserName = ExtractValue(adminNotesFromForm, "اسم المستخدم المطلوب:", "اسم المستخدم:");
        }

        if (string.IsNullOrWhiteSpace(requestedUserName))
        {
            requestedUserName = (request.Email ?? "").Split('@')[0];
        }

        string userName = await EnsureAvailableUserNameAsync(SanitizeUserName(requestedUserName));
        string? password = request.RequestedPassword?.Trim();
        if (string.IsNullOrWhiteSpace(password))
        {
            password = ExtractValue(adminNotesFromForm, "كلمة المرور المطلوبة:", "كلمة المرور:");
        }

        bool generatedTemporaryPassword = false;
        if (string.IsNullOrWhiteSpace(password))
        {
            password = GenerateTemporaryPassword();
            generatedTemporaryPassword = true;
        }

        ApplicationUser user = await ProvisionUserAsync(request, userName, password, generatedTemporaryPassword);
        if (!await userManager.IsInRoleAsync(user, RoleNames.NetworkAdministrator))
        {
            await userManager.AddToRoleAsync(user, RoleNames.NetworkAdministrator);
        }

        request.Status = JoinRequestStatus.Approved;
        request.UpdatedDate = DateTime.UtcNow;
        request.ProcessedByUserId = currentUser.Id;
        request.ProcessedDate = DateTime.UtcNow;
        request.AdminNotes = $"تمت معالجة الطلب بنجاح. اسم المستخدم: {user.UserName}";
        request.RequestedPassword = password;
        await context.SaveChangesAsync(ct);
        logger.LogInformation("تم قبول طلب مدير شبكة من التنبيهات: {UserName}", user.UserName);
        return generatedTemporaryPassword ? password : null;
    }

    private async Task<string?> ApproveCollectionPointRequestAsync(
        JoinRequest request,
        ApplicationUser currentUser,
        CancellationToken ct)
    {
        string requestedUserName = ExtractValue(request.Notes, "اسم المستخدم المطلوب:");
        if (string.IsNullOrWhiteSpace(requestedUserName))
        {
            requestedUserName = (request.Email ?? "").Split('@')[0];
        }

        string initialBalanceText = ExtractValue(request.Notes, "الرصيد الابتدائي المطلوب:");
        if (!decimal.TryParse(initialBalanceText, out decimal initialBalance))
        {
            initialBalance = 0m;
        }

        if (initialBalance < 0)
        {
            throw new InvalidOperationException("لا يمكن قبول الطلب: الرصيد الابتدائي المطلوب لا يمكن أن يكون سالباً.");
        }

        string userName = await EnsureAvailableUserNameAsync(SanitizeUserName(requestedUserName));
        string? password = request.RequestedPassword?.Trim();
        bool generatedTemporaryPassword = false;
        if (string.IsNullOrWhiteSpace(password))
        {
            password = GenerateTemporaryPassword();
            generatedTemporaryPassword = true;
        }

        ApplicationUser user = await ProvisionUserAsync(request, userName, password, generatedTemporaryPassword, clearNetwork: true);
        if (!await userManager.IsInRoleAsync(user, RoleNames.CollectionPoint))
        {
            await userManager.AddToRoleAsync(user, RoleNames.CollectionPoint);
        }

        CollectionPointAccount? account = await context.CollectionPointAccounts
            .FirstOrDefaultAsync(a => a.UserId == user.Id && a.NetworkId == null, ct);
        if (account == null)
        {
            context.CollectionPointAccounts.Add(new CollectionPointAccount
            {
                UserId = user.Id,
                NetworkId = null,
                Balance = initialBalance,
                CreatedAt = DateTime.Now,
                UpdatedAt = DateTime.Now
            });
        }
        else
        {
            account.Balance += initialBalance;
            account.UpdatedAt = DateTime.Now;
        }

        request.Status = JoinRequestStatus.Approved;
        request.UpdatedDate = DateTime.UtcNow;
        request.ProcessedByUserId = currentUser.Id;
        request.ProcessedDate = DateTime.UtcNow;
        request.AdminNotes = $"تمت معالجة طلب نقطة التحصيل بنجاح. اسم المستخدم: {user.UserName}";
        request.RequestedPassword = password;
        await context.SaveChangesAsync(ct);
        logger.LogInformation("تم قبول طلب نقطة تحصيل من التنبيهات: {UserName}", user.UserName);
        return generatedTemporaryPassword ? password : null;
    }

    private async Task<ApplicationUser> ProvisionUserAsync(
        JoinRequest request,
        string userName,
        string password,
        bool generatedTemporaryPassword,
        bool clearNetwork = false)
    {
        ApplicationUser? existingByEmail = string.IsNullOrWhiteSpace(request.Email)
            ? null
            : await userManager.FindByEmailAsync(request.Email);
        ApplicationUser? existingByUserName = await userManager.FindByNameAsync(userName);

        ApplicationUser user;
        if (existingByEmail != null)
        {
            user = existingByEmail;
            user.UserName = string.IsNullOrWhiteSpace(user.UserName) ? userName : user.UserName;
            user.FullName = string.IsNullOrWhiteSpace(user.FullName) ? request.FullName : user.FullName;
            user.PhoneNumber = string.IsNullOrWhiteSpace(user.PhoneNumber) ? request.PhoneNumber : user.PhoneNumber;
            user.Address = string.IsNullOrWhiteSpace(user.Address) ? request.Address : user.Address;
            user.IsActive = true;
            user.EmailConfirmed = true;
            if (clearNetwork)
            {
                user.NetworkId = null;
            }

            await userManager.UpdateAsync(user);
            IdentityResult resetResult = await JoinRequestPasswordHelper.ResetPasswordAsync(userManager, user, password);
            if (!resetResult.Succeeded)
            {
                throw new InvalidOperationException(
                    $"فشل في تحديث كلمة مرور الحساب الحالي: {string.Join(", ", resetResult.Errors.Select(e => e.Description))}");
            }

            JoinRequestPasswordHelper.ApplyPostProvisionPasswordPolicy(user, password, generatedTemporaryPassword);
            await userManager.UpdateAsync(user);
            return user;
        }

        if (existingByUserName != null)
        {
            userName = await EnsureAvailableUserNameAsync($"{userName}_{RandomNumberGenerator.GetInt32(100, 999)}");
        }

        user = new ApplicationUser
        {
            UserName = userName,
            Email = request.Email,
            FullName = request.FullName,
            PhoneNumber = request.PhoneNumber ?? "",
            Address = request.Address,
            CreatedDate = DateTime.UtcNow,
            IsActive = true,
            EmailConfirmed = true,
            NetworkId = clearNetwork ? null : request.NetworkId
        };

        IdentityResult createResult = await JoinRequestPasswordHelper.CreateUserAsync(userManager, user, password);
        if (!createResult.Succeeded)
        {
            throw new InvalidOperationException(
                $"فشل في إنشاء الحساب: {string.Join(", ", createResult.Errors.Select(e => e.Description))}");
        }

        JoinRequestPasswordHelper.ApplyPostProvisionPasswordPolicy(user, password, generatedTemporaryPassword);
        await userManager.UpdateAsync(user);
        return user;
    }

    private async Task<ApplicationUser?> ResolveUserAsync(ClaimsPrincipal principal)
    {
        string? userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return string.IsNullOrWhiteSpace(userId) ? null : await userManager.FindByIdAsync(userId);
    }

    private async Task<HashSet<int>> LoadAccessibleNetworkIdsAsync(
        ApplicationUser? currentUser,
        ClaimsPrincipal principal,
        CancellationToken ct)
    {
        if (principal.IsInRole(RoleNames.SystemAdministrator) || currentUser?.NetworkId is not int mainId)
        {
            return [];
        }

        List<int> ids = await context.Networks
            .AsNoTracking()
            .Where(n => n.Id == mainId || n.ParentNetworkId == mainId)
            .Select(n => n.Id)
            .ToListAsync(ct);
        return ids.ToHashSet();
    }

    private static bool CanDecide(JoinRequest request, ClaimsPrincipal principal, HashSet<int> accessibleNetworkIds)
    {
        if (request.RequestType is JoinRequestType.NetworkAdministrator or JoinRequestType.CollectionPoint)
        {
            return principal.IsInRole(RoleNames.SystemAdministrator);
        }

        if (principal.IsInRole(RoleNames.SystemAdministrator))
        {
            return true;
        }

        return principal.IsInRole(RoleNames.NetworkAdministrator) &&
               request.NetworkId is int networkId &&
               accessibleNetworkIds.Contains(networkId);
    }

    private static bool MatchesNotificationType(NotificationType type, JoinRequestType requestType) => type switch
    {
        NotificationType.ClientJoinRequestSubmitted => requestType == JoinRequestType.Client,
        NotificationType.EmployeeJoinRequestSubmitted => requestType == JoinRequestType.Employee,
        NotificationType.JoinRequestSubmitted =>
            requestType is JoinRequestType.NetworkAdministrator or JoinRequestType.CollectionPoint,
        _ => false
    };

    private static bool IsJoinNotification(NotificationType type) =>
        type is NotificationType.ClientJoinRequestSubmitted
            or NotificationType.EmployeeJoinRequestSubmitted
            or NotificationType.JoinRequestSubmitted;

    private static bool IsActionable(JoinRequestStatus status) =>
        status is JoinRequestStatus.Pending or JoinRequestStatus.UnderReview;

    private static NotificationAcceptRejectCapabilities Allowed(JoinRequest request)
    {
        bool provisionsAccount = request.RequestType is
            JoinRequestType.NetworkAdministrator or JoinRequestType.CollectionPoint;
        return new NotificationAcceptRejectCapabilities
        {
            CanAccept = true,
            CanReject = true,
            Confirm = provisionsAccount
                ? "قبول الطلب وإنشاء الحساب؟"
                : "قبول طلب الانضمام؟",
            AcceptLabel = "قبول",
            RejectLabel = "رفض"
        };
    }

    private static NotificationAcceptRejectCapabilities Denied() => new()
    {
        CanAccept = false,
        CanReject = false,
        Confirm = "قبول هذا الطلب؟",
        AcceptLabel = "قبول",
        RejectLabel = "رفض"
    };

    private async Task MarkNotificationReadAsync(UserNotification notification, CancellationToken ct)
    {
        if (notification.IsRead)
        {
            return;
        }

        notification.IsRead = true;
        notification.ReadAt = DateTime.Now;
        await context.SaveChangesAsync(ct);
    }

    private static string ExtractValue(string? source, params string[] labels)
    {
        if (string.IsNullOrWhiteSpace(source) || labels.Length == 0)
        {
            return string.Empty;
        }

        foreach (string label in labels)
        {
            int idx = source.IndexOf(label, StringComparison.OrdinalIgnoreCase);
            if (idx < 0)
            {
                continue;
            }

            string value = source[(idx + label.Length)..].Trim();
            int lineBreak = value.IndexOfAny(['\r', '\n']);
            if (lineBreak >= 0)
            {
                value = value[..lineBreak].Trim();
            }

            if (!string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
        }

        return string.Empty;
    }

    private static string SanitizeUserName(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return "network_admin";
        }

        string filtered = new string(raw.Trim().Where(ch => char.IsLetterOrDigit(ch) || ch is '.' or '_' or '-').ToArray());
        return string.IsNullOrWhiteSpace(filtered) ? "network_admin" : filtered;
    }

    private async Task<string> EnsureAvailableUserNameAsync(string baseUserName)
    {
        string candidate = baseUserName;
        ApplicationUser? exists = await userManager.FindByNameAsync(candidate);
        if (exists == null)
        {
            return candidate;
        }

        for (int i = 0; i < 20; i++)
        {
            candidate = $"{baseUserName}{RandomNumberGenerator.GetInt32(100, 999)}";
            exists = await userManager.FindByNameAsync(candidate);
            if (exists == null)
            {
                return candidate;
            }
        }

        return $"{baseUserName}{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
    }

    private static string GenerateTemporaryPassword()
    {
        char upper = (char)('A' + RandomNumberGenerator.GetInt32(0, 26));
        char lower = (char)('a' + RandomNumberGenerator.GetInt32(0, 26));
        char digit = (char)('0' + RandomNumberGenerator.GetInt32(0, 10));
        char[] symbols = ['@', '#', '!', '$', '%'];
        char symbol = symbols[RandomNumberGenerator.GetInt32(0, symbols.Length)];
        int suffix = RandomNumberGenerator.GetInt32(10000, 99999);
        return $"Rt{upper}{lower}{digit}{symbol}{suffix}";
    }
}
