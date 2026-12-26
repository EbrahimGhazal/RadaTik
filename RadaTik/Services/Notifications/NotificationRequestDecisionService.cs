using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services.Clients;
using RadaTik.Services.CollectionPoint;
using RadaTik.Services.JoinRequests;

namespace RadaTik.Services.Notifications;

public sealed class NotificationRequestDecisionService(
    ApplicationDbContext context,
    IClientWalletTopUpApprovalService clientWalletTopUpApproval,
    ICollectionPointTopUpApprovalService collectionPointTopUpApproval,
    IUserNotificationInboxService inbox,
    IPermissionService permissionService,
    ISpeedChangeRequestExecutionService speedChangeExecution,
    IJoinRequestNotificationDecisionService joinRequests) : INotificationRequestDecisionService
{
    public async Task<NotificationAcceptRejectCapabilities> ResolveAcceptRejectCapabilitiesAsync(
        UserNotification notification,
        ClaimsPrincipal principal,
        CancellationToken ct = default)
    {
        IReadOnlyDictionary<int, NotificationAcceptRejectCapabilities> many =
            await ResolveManyAsync([notification], principal, ct);
        return many.TryGetValue(notification.Id, out NotificationAcceptRejectCapabilities? caps)
            ? caps
            : Denied("قبول هذا الطلب؟", "قبول الطلب", "رفض الطلب");
    }

    public async Task<IReadOnlyDictionary<int, NotificationAcceptRejectCapabilities>> ResolveManyAsync(
        IReadOnlyList<UserNotification> notifications,
        ClaimsPrincipal principal,
        CancellationToken ct = default)
    {
        Dictionary<int, NotificationAcceptRejectCapabilities> result = new();
        foreach (UserNotification notification in notifications)
        {
            result[notification.Id] = Denied("قبول هذا الطلب؟", "قبول الطلب", "رفض الطلب");
        }

        List<int> walletIds = [];
        List<int> speedIds = [];
        List<int> collectionIds = [];
        List<UserNotification> joinNotes = [];
        foreach (UserNotification notification in notifications)
        {
            int? entityId = NotificationInbox.TryParseEntityId(notification.Key);
            switch (notification.Type)
            {
                case NotificationType.ClientWalletTopUpRequestSubmitted when entityId is int walletId:
                    walletIds.Add(walletId);
                    break;
                case NotificationType.SpeedChangeRequestSubmitted when entityId is int speedId:
                    speedIds.Add(speedId);
                    break;
                case NotificationType.CollectionPointTopUpRequestSubmitted when entityId is int collectionId:
                    collectionIds.Add(collectionId);
                    break;
                case NotificationType.ClientJoinRequestSubmitted:
                case NotificationType.EmployeeJoinRequestSubmitted:
                case NotificationType.JoinRequestSubmitted:
                    joinNotes.Add(notification);
                    break;
            }
        }

        Dictionary<int, ClientWalletTopUpRequestStatus> walletStatuses = walletIds.Count == 0
            ? []
            : await context.ClientWalletTopUpRequests
                .AsNoTracking()
                .Where(r =>
                    walletIds.Contains(r.Id) &&
                    r.RecipientTarget == ClientWalletTopUpRecipientTarget.CompanyManager)
                .ToDictionaryAsync(r => r.Id, r => r.Status, ct);

        bool canApproveSpeed = speedIds.Count > 0 &&
            await permissionService.HasPermissionAsync(principal, "SpeedChange.Approve");
        Dictionary<int, SpeedChangeRequestStatus> speedStatuses = !canApproveSpeed || speedIds.Count == 0
            ? []
            : await context.SpeedChangeRequests
                .AsNoTracking()
                .Where(r => speedIds.Contains(r.Id))
                .ToDictionaryAsync(r => r.Id, r => r.Status, ct);

        bool isSystemAdmin = principal.IsInRole(RoleNames.SystemAdministrator);
        Dictionary<int, CollectionPointTopUpStatus> collectionStatuses = !isSystemAdmin || collectionIds.Count == 0
            ? []
            : await context.CollectionPointTopUpRequests
                .AsNoTracking()
                .Where(r =>
                    collectionIds.Contains(r.Id) &&
                    r.RequestTargetType == CollectionPointTopUpTarget.SystemAdmin)
                .ToDictionaryAsync(r => r.Id, r => r.Status, ct);

        IReadOnlyDictionary<int, NotificationAcceptRejectCapabilities> joinCaps = joinNotes.Count == 0
            ? new Dictionary<int, NotificationAcceptRejectCapabilities>()
            : await joinRequests.ResolveManyAsync(joinNotes, currentUser: null, principal, ct);

        foreach (UserNotification notification in notifications)
        {
            int? entityId = NotificationInbox.TryParseEntityId(notification.Key);
            if (notification.Type == NotificationType.ClientWalletTopUpRequestSubmitted &&
                entityId is int walletId &&
                walletStatuses.TryGetValue(walletId, out ClientWalletTopUpRequestStatus walletStatus) &&
                walletStatus == ClientWalletTopUpRequestStatus.Pending)
            {
                result[notification.Id] = Allowed(
                    "تأكيد قبول الطلب وإضافة الرصيد لمحفظة المشترك؟",
                    "قبول",
                    "رفض");
            }
            else if (notification.Type == NotificationType.SpeedChangeRequestSubmitted &&
                     canApproveSpeed &&
                     entityId is int speedId &&
                     speedStatuses.TryGetValue(speedId, out SpeedChangeRequestStatus speedStatus) &&
                     speedStatus == SpeedChangeRequestStatus.Pending)
            {
                result[notification.Id] = Allowed(
                    "تأكيد قبول طلب تغيير السرعة؟",
                    "قبول",
                    "رفض");
            }
            else if (notification.Type == NotificationType.CollectionPointTopUpRequestSubmitted &&
                     isSystemAdmin &&
                     entityId is int collectionId &&
                     collectionStatuses.TryGetValue(collectionId, out CollectionPointTopUpStatus collectionStatus) &&
                     collectionStatus == CollectionPointTopUpStatus.Pending)
            {
                result[notification.Id] = Allowed(
                    "قبول الطلب؟ سيتم إضافة المبلغ إلى رصيد نقطة التحصيل.",
                    "قبول الطلب",
                    "رفض الطلب");
            }
            else if (joinCaps.TryGetValue(notification.Id, out NotificationAcceptRejectCapabilities? joinCap))
            {
                result[notification.Id] = joinCap;
            }
        }

        return result;
    }

    public Task<NotificationRequestDecisionResult> AcceptAsync(
        UserNotification notification,
        ApplicationUser currentUser,
        ClaimsPrincipal principal,
        string? notes = null,
        CancellationToken ct = default) =>
        notification.Type switch
        {
            NotificationType.CollectionPointTopUpRequestSubmitted =>
                AcceptCollectionPointTopUpAsync(notification, currentUser, principal, notes, ct),
            NotificationType.ClientWalletTopUpRequestSubmitted =>
                AcceptClientWalletTopUpAsync(notification, currentUser, notes, ct),
            NotificationType.SpeedChangeRequestSubmitted =>
                AcceptSpeedChangeAsync(notification, currentUser, principal, notes, ct),
            NotificationType.ClientJoinRequestSubmitted
                or NotificationType.EmployeeJoinRequestSubmitted
                or NotificationType.JoinRequestSubmitted =>
                joinRequests.AcceptAsync(notification, currentUser, principal, notes, ct),
            _ => Task.FromResult(NotificationRequestDecisionResult.Error(
                "لا يمكن قبول هذا النوع من التنبيهات من هنا."))
        };

    public Task<NotificationRequestDecisionResult> RejectAsync(
        UserNotification notification,
        ApplicationUser currentUser,
        ClaimsPrincipal principal,
        string? notes = null,
        CancellationToken ct = default) =>
        notification.Type switch
        {
            NotificationType.CollectionPointTopUpRequestSubmitted =>
                RejectCollectionPointTopUpAsync(notification, currentUser, principal, notes, ct),
            NotificationType.ClientWalletTopUpRequestSubmitted =>
                RejectClientWalletTopUpAsync(notification, currentUser, notes, ct),
            NotificationType.SpeedChangeRequestSubmitted =>
                RejectSpeedChangeAsync(notification, currentUser, principal, notes, ct),
            NotificationType.ClientJoinRequestSubmitted
                or NotificationType.EmployeeJoinRequestSubmitted
                or NotificationType.JoinRequestSubmitted =>
                joinRequests.RejectAsync(notification, currentUser, principal, notes, ct),
            _ => Task.FromResult(NotificationRequestDecisionResult.Error(
                "لا يمكن رفض هذا النوع من التنبيهات من هنا."))
        };

    private async Task<NotificationRequestDecisionResult> AcceptSpeedChangeAsync(
        UserNotification notification,
        ApplicationUser currentUser,
        ClaimsPrincipal principal,
        string? adminNotes,
        CancellationToken ct)
    {
        if (!await permissionService.HasPermissionAsync(principal, "SpeedChange.Approve"))
        {
            return NotificationRequestDecisionResult.Error(
                "ليس لديك صلاحية الموافقة على طلبات تغيير السرعة.");
        }

        int? requestId = NotificationInbox.TryParseEntityId(notification.Key);
        if (requestId is not int id)
        {
            return NotificationRequestDecisionResult.Error("تعذّر تحديد رقم الطلب المرتبط بالتنبيه.");
        }

        SpeedChangeExecutionResult outcome = await speedChangeExecution.ApproveAsync(
            id,
            currentUser.Id,
            adminNotes,
            applyNow: true,
            ct);

        if (!outcome.Success)
        {
            return NotificationRequestDecisionResult.Error(outcome.Message);
        }

        await MarkNotificationReadAsync(notification, ct);
        return NotificationRequestDecisionResult.Success(outcome.Message);
    }

    private async Task<NotificationRequestDecisionResult> RejectSpeedChangeAsync(
        UserNotification notification,
        ApplicationUser currentUser,
        ClaimsPrincipal principal,
        string? notes,
        CancellationToken ct)
    {
        if (!await permissionService.HasPermissionAsync(principal, "SpeedChange.Approve"))
        {
            return NotificationRequestDecisionResult.Error(
                "ليس لديك صلاحية رفض طلبات تغيير السرعة.");
        }

        int? requestId = NotificationInbox.TryParseEntityId(notification.Key);
        if (requestId is not int id)
        {
            return NotificationRequestDecisionResult.Error("تعذّر تحديد رقم الطلب المرتبط بالتنبيه.");
        }

        SpeedChangeRequest? request = await context.SpeedChangeRequests
            .FirstOrDefaultAsync(r => r.Id == id, ct);
        if (request == null)
        {
            return NotificationRequestDecisionResult.Error("الطلب غير موجود.");
        }

        if (request.Status != SpeedChangeRequestStatus.Pending)
        {
            return NotificationRequestDecisionResult.Error("لا يمكن رفض طلب غير معلّق.");
        }

        string reason = string.IsNullOrWhiteSpace(notes) ? "مرفوض من صفحة التنبيهات" : notes.Trim();
        request.Status = SpeedChangeRequestStatus.Rejected;
        request.ProcessedDate = DateTime.Now;
        request.ProcessedById = currentUser.Id;
        request.RejectionReason = reason;

        if (!notification.IsRead)
        {
            notification.IsRead = true;
            notification.ReadAt = DateTime.Now;
        }

        await context.SaveChangesAsync(ct);
        return NotificationRequestDecisionResult.Success("تم رفض طلب تغيير السرعة.");
    }

    private async Task<NotificationRequestDecisionResult> AcceptClientWalletTopUpAsync(
        UserNotification notification,
        ApplicationUser currentUser,
        string? adminNotes,
        CancellationToken ct)
    {
        int? requestId = NotificationInbox.TryParseEntityId(notification.Key);
        if (requestId is not int id)
        {
            return NotificationRequestDecisionResult.Error("تعذّر تحديد رقم الطلب المرتبط بالتنبيه.");
        }

        ClientWalletTopUpApprovalResult result = await clientWalletTopUpApproval.ApproveAsync(
            id,
            currentUser.Id,
            ClientWalletTopUpRecipientTarget.CompanyManager,
            null,
            adminNotes);

        if (!result.Success)
        {
            return NotificationRequestDecisionResult.Error(
                result.ErrorMessage ?? "تعذر الموافقة على الطلب.");
        }

        await MarkNotificationReadAsync(notification, ct);
        return NotificationRequestDecisionResult.Success("تمت إضافة الرصيد المطلوب لمحفظة المشترك.");
    }

    private async Task<NotificationRequestDecisionResult> RejectClientWalletTopUpAsync(
        UserNotification notification,
        ApplicationUser currentUser,
        string? adminNotes,
        CancellationToken ct)
    {
        int? requestId = NotificationInbox.TryParseEntityId(notification.Key);
        if (requestId is not int id)
        {
            return NotificationRequestDecisionResult.Error("تعذّر تحديد رقم الطلب المرتبط بالتنبيه.");
        }

        ClientWalletTopUpApprovalResult result = await clientWalletTopUpApproval.RejectAsync(
            id,
            currentUser.Id,
            ClientWalletTopUpRecipientTarget.CompanyManager,
            null,
            adminNotes);

        if (!result.Success)
        {
            return NotificationRequestDecisionResult.Error(
                result.ErrorMessage ?? "تعذر رفض الطلب.");
        }

        await MarkNotificationReadAsync(notification, ct);
        return NotificationRequestDecisionResult.Success("تم رفض طلب التغذية.");
    }

    private async Task<NotificationRequestDecisionResult> AcceptCollectionPointTopUpAsync(
        UserNotification notification,
        ApplicationUser currentUser,
        ClaimsPrincipal principal,
        string? adminNotes,
        CancellationToken ct)
    {
        if (!principal.IsInRole(RoleNames.SystemAdministrator))
        {
            return NotificationRequestDecisionResult.Error(
                "صلاحية مدير النظام مطلوبة لقبول هذا الطلب.");
        }

        int? requestId = NotificationInbox.TryParseEntityId(notification.Key);
        if (requestId is not int id)
        {
            return NotificationRequestDecisionResult.Error("تعذّر تحديد رقم الطلب المرتبط بالتنبيه.");
        }

        CollectionPointTopUpApprovalResult result =
            await collectionPointTopUpApproval.ApproveSystemAdminAsync(
                id, currentUser.Id, adminNotes, ct);

        if (!string.IsNullOrWhiteSpace(result.InfoMessage))
        {
            return NotificationRequestDecisionResult.Info(result.InfoMessage);
        }

        if (!result.Success)
        {
            return NotificationRequestDecisionResult.Error(
                result.ErrorMessage ?? "تعذر تنفيذ قبول الطلب.");
        }

        await inbox.MarkReadIfUnreadAsync(notification, ct);
        return NotificationRequestDecisionResult.Success(
            $"تم قبول الطلب وإضافة {result.Amount:N0} ل.س إلى رصيد نقطة التحصيل.");
    }

    private async Task<NotificationRequestDecisionResult> RejectCollectionPointTopUpAsync(
        UserNotification notification,
        ApplicationUser currentUser,
        ClaimsPrincipal principal,
        string? adminNotes,
        CancellationToken ct)
    {
        if (!principal.IsInRole(RoleNames.SystemAdministrator))
        {
            return NotificationRequestDecisionResult.Error(
                "صلاحية مدير النظام مطلوبة لرفض هذا الطلب.");
        }

        int? requestId = NotificationInbox.TryParseEntityId(notification.Key);
        if (requestId is not int id)
        {
            return NotificationRequestDecisionResult.Error("تعذّر تحديد رقم الطلب المرتبط بالتنبيه.");
        }

        CollectionPointTopUpApprovalResult result =
            await collectionPointTopUpApproval.RejectSystemAdminAsync(
                id, currentUser.Id, adminNotes, ct);

        if (!string.IsNullOrWhiteSpace(result.InfoMessage))
        {
            return NotificationRequestDecisionResult.Info(result.InfoMessage);
        }

        if (!result.Success)
        {
            return NotificationRequestDecisionResult.Error(
                result.ErrorMessage ?? "تعذر رفض الطلب.");
        }

        await inbox.MarkReadIfUnreadAsync(notification, ct);
        return NotificationRequestDecisionResult.Success("تم رفض الطلب.");
    }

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

    private static NotificationAcceptRejectCapabilities Allowed(
        string confirm,
        string acceptLabel,
        string rejectLabel) =>
        new()
        {
            CanAccept = true,
            CanReject = true,
            Confirm = confirm,
            AcceptLabel = acceptLabel,
            RejectLabel = rejectLabel
        };

    private static NotificationAcceptRejectCapabilities Denied(
        string confirm,
        string acceptLabel,
        string rejectLabel) =>
        new()
        {
            CanAccept = false,
            CanReject = false,
            Confirm = confirm,
            AcceptLabel = acceptLabel,
            RejectLabel = rejectLabel
        };
}
