using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;
using RadaTik.Services.Clients;
using RadaTik.Services.CollectionPoint;

namespace RadaTik.Services.Notifications;

public sealed class NotificationRequestDecisionService(
    ApplicationDbContext context,
    IClientWalletTopUpApprovalService clientWalletTopUpApproval,
    ICollectionPointTopUpApprovalService collectionPointTopUpApproval,
    IUserNotificationInboxService inbox,
    IPermissionService permissionService,
    ISpeedChangeRequestExecutionService speedChangeExecution) : INotificationRequestDecisionService
{
    public async Task<NotificationAcceptRejectCapabilities> ResolveAcceptRejectCapabilitiesAsync(
        UserNotification notification,
        ClaimsPrincipal principal,
        CancellationToken ct = default)
    {
        const string defaultConfirm = "قبول هذا الطلب؟";
        const string defaultAccept = "قبول الطلب";
        const string defaultReject = "رفض الطلب";

        if (notification.Type == NotificationType.ClientWalletTopUpRequestSubmitted)
        {
            int? requestId = NotificationInbox.TryParseEntityId(notification.Key);
            if (requestId is not int id)
            {
                return Denied(defaultConfirm, "قبول", "رفض");
            }

            ClientWalletTopUpRequestStatus? status = await context.ClientWalletTopUpRequests
                .AsNoTracking()
                .Where(r =>
                    r.Id == id &&
                    r.RecipientTarget == ClientWalletTopUpRecipientTarget.CompanyManager)
                .Select(r => (ClientWalletTopUpRequestStatus?)r.Status)
                .FirstOrDefaultAsync(ct);

            if (status != ClientWalletTopUpRequestStatus.Pending)
            {
                return Denied(defaultConfirm, "قبول", "رفض");
            }

            return new NotificationAcceptRejectCapabilities
            {
                CanAccept = true,
                CanReject = true,
                Confirm = "تأكيد قبول الطلب وإضافة الرصيد لمحفظة المشترك؟",
                AcceptLabel = "قبول",
                RejectLabel = "رفض"
            };
        }

        if (notification.Type == NotificationType.SpeedChangeRequestSubmitted)
        {
            if (!await permissionService.HasPermissionAsync(principal, "SpeedChange.Approve"))
            {
                return Denied(defaultConfirm, "قبول", "رفض");
            }

            int? requestId = NotificationInbox.TryParseEntityId(notification.Key);
            if (requestId is not int id)
            {
                return Denied(defaultConfirm, "قبول", "رفض");
            }

            SpeedChangeRequestStatus? status = await context.SpeedChangeRequests
                .AsNoTracking()
                .Where(r => r.Id == id)
                .Select(r => (SpeedChangeRequestStatus?)r.Status)
                .FirstOrDefaultAsync(ct);

            if (status != SpeedChangeRequestStatus.Pending)
            {
                return Denied(defaultConfirm, "قبول", "رفض");
            }

            return new NotificationAcceptRejectCapabilities
            {
                CanAccept = true,
                CanReject = true,
                Confirm = "تأكيد قبول طلب تغيير السرعة؟",
                AcceptLabel = "قبول",
                RejectLabel = "رفض"
            };
        }

        if (notification.Type != NotificationType.CollectionPointTopUpRequestSubmitted)
        {
            return Denied(defaultConfirm, defaultAccept, defaultReject);
        }

        if (!principal.IsInRole(RoleNames.SystemAdministrator))
        {
            return Denied(defaultConfirm, defaultAccept, defaultReject);
        }

        int? cpRequestId = NotificationInbox.TryParseEntityId(notification.Key);
        if (cpRequestId is not int cpId)
        {
            return Denied(defaultConfirm, defaultAccept, defaultReject);
        }

        CollectionPointTopUpStatus? cpStatus = await context.CollectionPointTopUpRequests
            .AsNoTracking()
            .Where(r => r.Id == cpId && r.RequestTargetType == CollectionPointTopUpTarget.SystemAdmin)
            .Select(r => (CollectionPointTopUpStatus?)r.Status)
            .FirstOrDefaultAsync(ct);

        if (cpStatus != CollectionPointTopUpStatus.Pending)
        {
            return Denied(defaultConfirm, defaultAccept, defaultReject);
        }

        return new NotificationAcceptRejectCapabilities
        {
            CanAccept = true,
            CanReject = true,
            Confirm = "قبول الطلب؟ سيتم إضافة المبلغ إلى رصيد نقطة التحصيل.",
            AcceptLabel = defaultAccept,
            RejectLabel = defaultReject
        };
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
