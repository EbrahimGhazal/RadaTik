using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;

namespace RadaTik.Services;

public interface IRequestNotificationService
{
    Task NotifyMaintenanceRequestSubmittedAsync(
        MaintenanceRequest request,
        int? networkId,
        string? clientName,
        string? clientUserName);

    Task NotifySpeedChangeRequestSubmittedAsync(
        SpeedChangeRequest request,
        string? clientName,
        string? fromProfileName,
        string? toProfileName,
        int? networkId);

    Task NotifyClientJoinRequestSubmittedAsync(JoinRequest request);
    Task NotifyEmployeeJoinRequestSubmittedAsync(JoinRequest request);
    Task NotifyJoinRequestSubmittedAsync(JoinRequest request);

    Task NotifyClientTopUpSubmittedAsync(
        int clientId,
        int? networkId,
        decimal amount,
        string sourceDisplayName,
        string? actorDisplayName);

    Task NotifyCollectionPointTopUpRequestSubmittedAsync(
        CollectionPointTopUpRequest request,
        string? requesterDisplayName);

    Task NotifyCompanyWalletTopUpRequestSubmittedAsync(
        NetworkTopUpRequest request,
        string? companyName,
        string? requesterDisplayName);

    Task NotifyCompanyWalletTopUpRequestOverdueAsync(
        NetworkTopUpRequest request,
        string? companyName,
        string waitingAgeLabel);

    Task NotifyCompanyWalletTopUpRequestDecidedAsync(
        NetworkTopUpRequest request,
        bool approved,
        string? decidedByDisplayName);

    Task NotifyClientWalletTopUpRequestSubmittedAsync(
        ClientWalletTopUpRequest request,
        string? clientDisplayName);

    Task NotifySmartPayProofSubmittedAsync(
        ClientPaymentIntent intent,
        string? clientDisplayName);

    Task NotifySmartPaySettledAsync(
        ClientPaymentIntent intent,
        string? clientDisplayName,
        int cyclesApplied,
        decimal allocatedToSubscription,
        decimal allocatedToWallet,
        DateTime? newExpirationDate);

    Task NotifySmartPayRejectedAsync(
        ClientPaymentIntent intent,
        string? clientDisplayName);

    Task NotifyMaintenanceInvoiceIssuedAsync(
        MaintenanceInvoice invoice,
        string? clientUserName,
        string? clientName);

    Task NotifyMaintenanceInvoicePaidAsync(MaintenanceInvoice invoice);

    Task NotifyPasswordResetRequestedAsync(
        PasswordResetRequest request,
        string? requesterDisplayName,
        bool escalateToSystemAdmin);
}

/// <summary>
/// Centralized in-app notifications for newly submitted requests.
/// </summary>
public class RequestNotificationService : IRequestNotificationService
{
    private readonly ApplicationDbContext _context;
    private readonly ILogger<RequestNotificationService> _logger;

    public RequestNotificationService(
        ApplicationDbContext context,
        ILogger<RequestNotificationService> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task NotifyMaintenanceRequestSubmittedAsync(
        MaintenanceRequest request,
        int? networkId,
        string? clientName,
        string? clientUserName)
    {
        List<string> recipients = await GetCompanyAdminRecipientsAsync(networkId);
        if (recipients.Count == 0)
        {
            return;
        }

        string title = "طلب صيانة جديد";
        string message = $"تم تقديم طلب صيانة جديد من المشترك {(clientName ?? clientUserName ?? $"#{request.ClientId}")}.";

        await CreateNotificationsAsync(
            recipients,
            NotificationType.MaintenanceRequestSubmitted,
            title,
            message,
            $"MaintenanceRequestSubmitted:{request.Id}",
            networkId);
    }

    public async Task NotifySpeedChangeRequestSubmittedAsync(
        SpeedChangeRequest request,
        string? clientName,
        string? fromProfileName,
        string? toProfileName,
        int? networkId)
    {
        List<string> recipients = await GetCompanyAdminRecipientsAsync(networkId);
        if (recipients.Count == 0)
        {
            return;
        }

        string title = "طلب تغيير سرعة جديد";
        string message = $"تم تقديم طلب تغيير سرعة من {(clientName ?? $"العميل #{request.ClientId}")} من باقة {(fromProfileName ?? "-")} إلى {(toProfileName ?? "-")}.";

        await CreateNotificationsAsync(
            recipients,
            NotificationType.SpeedChangeRequestSubmitted,
            title,
            message,
            $"SpeedChangeRequestSubmitted:{request.Id}",
            networkId);
    }

    public async Task NotifyClientJoinRequestSubmittedAsync(JoinRequest request)
    {
        List<string> recipients = await GetSystemAdminRecipientsAsync();
        if (recipients.Count == 0)
        {
            return;
        }

        string title = "طلب انضمام عميل جديد";
        string message = $"تم تقديم طلب انضمام جديد كعميل من {request.FullName} ({request.Email}).";

        await CreateNotificationsAsync(
            recipients,
            NotificationType.ClientJoinRequestSubmitted,
            title,
            message,
            $"ClientJoinRequestSubmitted:{request.Id}",
            null);
    }

    public async Task NotifyEmployeeJoinRequestSubmittedAsync(JoinRequest request)
    {
        List<string> recipients = await GetSystemAdminRecipientsAsync();
        if (recipients.Count == 0)
        {
            return;
        }

        string title = "طلب انضمام موظف جديد";
        string message = $"تم تقديم طلب انضمام جديد كموظف من {request.FullName} ({request.Email}).";

        await CreateNotificationsAsync(
            recipients,
            NotificationType.EmployeeJoinRequestSubmitted,
            title,
            message,
            $"EmployeeJoinRequestSubmitted:{request.Id}",
            null);
    }

    /// <summary>
    /// إشعار مدير النظام بطلب انضمام (مدير شركة أو نقطة تحصيل).
    /// </summary>
    public async Task NotifyJoinRequestSubmittedAsync(JoinRequest request)
    {
        if (request.RequestType != JoinRequestType.NetworkAdministrator &&
            request.RequestType != JoinRequestType.CollectionPoint)
        {
            return;
        }

        List<string> recipients = await GetSystemAdminRecipientsAsync();
        if (recipients.Count == 0)
        {
            return;
        }

        string typeLabel = request.RequestType == JoinRequestType.CollectionPoint
            ? "نقطة تحصيل"
            : "مدير شركة";
        string title = "طلب انضمام جديد";
        string message = $"تم تقديم طلب انضمام ({typeLabel}) من {request.FullName} ({request.Email}).";

        await CreateNotificationsAsync(
            recipients,
            NotificationType.JoinRequestSubmitted,
            title,
            message,
            $"JoinRequestSubmitted:{request.Id}",
            null);
    }

    public async Task NotifyClientTopUpSubmittedAsync(
        int clientId,
        int? networkId,
        decimal amount,
        string sourceDisplayName,
        string? actorDisplayName)
    {
        List<string> recipients = await GetCompanyAdminRecipientsAsync(networkId);
        if (recipients.Count == 0)
        {
            return;
        }

        string? clientName = await _context.Clients
            .AsNoTracking()
            .Where(c => c.Id == clientId)
            .Select(c => c.Name)
            .FirstOrDefaultAsync();

        string title = "تغذية رصيد مشترك";
        string message = NotificationInbox.BuildClientTopUpMessage(
            clientId,
            clientName,
            amount,
            sourceDisplayName,
            actorDisplayName);

        await CreateNotificationsAsync(
            recipients,
            NotificationType.ClientTopUpSubmitted,
            title,
            message,
            $"ClientTopUpSubmitted:{clientId}:{DateTime.Now:yyyyMMddHHmmss}",
            networkId);
    }

    public async Task NotifyCollectionPointTopUpRequestSubmittedAsync(
        CollectionPointTopUpRequest request,
        string? requesterDisplayName)
    {
        List<string> recipients = await GetSystemAdminRecipientsAsync();

        if (recipients.Count == 0)
        {
            return;
        }

        int? networkId = request.CollectionPointAccount?.NetworkId;

        string title = "طلب تغذية رصيد من نقطة تحصيل";
        string message = $"تم تقديم طلب تغذية رصيد بمبلغ {request.Amount:N0} ل.س من نقطة التحصيل {(requesterDisplayName ?? request.RequestedByUserId)}.";

        await CreateNotificationsAsync(
            recipients,
            NotificationType.CollectionPointTopUpRequestSubmitted,
            title,
            message,
            $"CollectionPointTopUpRequestSubmitted:{request.Id}",
            networkId);
    }

    public async Task NotifyCompanyWalletTopUpRequestSubmittedAsync(
        NetworkTopUpRequest request,
        string? companyName,
        string? requesterDisplayName)
    {
        List<string> recipients = await GetSystemAdminFamilyRecipientsAsync();
        if (recipients.Count == 0)
        {
            return;
        }

        string company = companyName ?? $"#{request.NetworkId}";
        string requester = requesterDisplayName ?? request.RequestedByUserId;
        string method = request.PaymentMethod?.Name ?? request.Method ?? "—";
        string title = "طلب تغذية محفظة شركة";
        string message =
            $"طلب #{request.Id} من «{company}» بمبلغ {request.Amount:N0} ل.س.ج عبر {method} — الطالب: {requester}. يرجى المراجعة والاعتماد.";

        await CreateNotificationsAsync(
            recipients,
            NotificationType.CompanyWalletTopUpRequestSubmitted,
            title,
            message,
            $"CompanyWalletTopUpRequestSubmitted:{request.Id}",
            request.NetworkId);
    }

    public async Task NotifyCompanyWalletTopUpRequestOverdueAsync(
        NetworkTopUpRequest request,
        string? companyName,
        string waitingAgeLabel)
    {
        List<string> recipients = await GetSystemAdminFamilyRecipientsAsync();
        if (recipients.Count == 0)
        {
            return;
        }

        string company = companyName ?? $"#{request.NetworkId}";
        string title = "تأخير اعتماد تغذية شركة";
        string message =
            $"طلب #{request.Id} لـ «{company}» ما زال معلّقاً منذ {waitingAgeLabel} (مبلغ {request.Amount:N0} ل.س.ج). راجع طلبات التمويل فوراً.";

        // مفتاح ساعي يمنع تكرار الإلحاح أكثر من مرة كل ساعة لكل طلب.
        string slot = DateTime.Now.ToString("yyyyMMddHH");
        await CreateNotificationsAsync(
            recipients,
            NotificationType.CompanyWalletTopUpRequestOverdue,
            title,
            message,
            $"CompanyWalletTopUpRequestOverdue:{request.Id}:{slot}",
            request.NetworkId,
            useStableKey: true);
    }

    public async Task NotifyCompanyWalletTopUpRequestDecidedAsync(
        NetworkTopUpRequest request,
        bool approved,
        string? decidedByDisplayName)
    {
        HashSet<string> recipients = new(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(request.RequestedByUserId))
        {
            recipients.Add(request.RequestedByUserId);
        }

        string? managerUserId = await _context.Networks
            .AsNoTracking()
            .Where(n => n.Id == request.NetworkId)
            .Select(n => n.ManagerUserId)
            .FirstOrDefaultAsync();
        if (!string.IsNullOrWhiteSpace(managerUserId))
        {
            recipients.Add(managerUserId);
        }

        if (recipients.Count == 0)
        {
            return;
        }

        string actor = string.IsNullOrWhiteSpace(decidedByDisplayName) ? "إدارة النظام" : decidedByDisplayName!;
        string title = approved ? "تم اعتماد تغذية المحفظة" : "رُفض طلب تغذية المحفظة";
        string message = approved
            ? $"اعتمد {actor} طلب التغذية #{request.Id} بمبلغ {request.Amount:N0} ل.س.ج وأُضيف الرصيد لمحفظة الشركة."
            : $"رفض {actor} طلب التغذية #{request.Id} بمبلغ {request.Amount:N0} ل.س.ج. راجع الملاحظات أو أعد الإرسال.";

        await CreateNotificationsAsync(
            recipients,
            NotificationType.CompanyWalletTopUpRequestDecided,
            title,
            message,
            $"CompanyWalletTopUpRequestDecided:{request.Id}:{(approved ? "A" : "R")}",
            request.NetworkId);
    }

    /// <summary>
    /// إشعار مدير الشركة أو مستخدم نقطة التحصيل المختارة بطلب تغذية رصيد من المشترك.
    /// </summary>
    public async Task NotifyClientWalletTopUpRequestSubmittedAsync(
        ClientWalletTopUpRequest request,
        string? clientDisplayName)
    {
        List<string> recipients;
        int? networkId = request.NetworkId;

        if (request.RecipientTarget == ClientWalletTopUpRecipientTarget.CompanyManager)
        {
            recipients = await GetCompanyAdminRecipientsAsync(networkId);
        }
        else
        {
            recipients = new List<string>();
            if (request.TargetCollectionPointAccountId.HasValue)
            {
                string? userId = await _context.CollectionPointAccounts
                    .AsNoTracking()
                    .Where(a => a.Id == request.TargetCollectionPointAccountId.Value)
                    .Select(a => a.UserId)
                    .FirstOrDefaultAsync();
                if (!string.IsNullOrWhiteSpace(userId))
                {
                    recipients.Add(userId);
                }
            }
        }

        if (recipients.Count == 0)
        {
            return;
        }

        string title = "طلب تغذية رصيد من مشترك";
        string targetLabel = request.RecipientTarget == ClientWalletTopUpRecipientTarget.CompanyManager
            ? "مدير الشركة"
            : "نقطة التحصيل";
        string message = $"تم تقديم طلب تغذية رصيد بمبلغ {request.Amount:N0} ل.س من المشترك {(clientDisplayName ?? $"#{request.ClientId}")} — الجهة: {targetLabel}.";

        await CreateNotificationsAsync(
            recipients,
            NotificationType.ClientWalletTopUpRequestSubmitted,
            title,
            message,
            $"ClientWalletTopUpRequestSubmitted:{request.Id}",
            networkId);
    }

    public async Task NotifySmartPayProofSubmittedAsync(
        ClientPaymentIntent intent,
        string? clientDisplayName)
    {
        List<string> recipients;
        int? networkId = intent.NetworkId;

        if (intent.RecipientTarget == ClientWalletTopUpRecipientTarget.CompanyManager)
        {
            recipients = await GetCompanyAdminRecipientsAsync(networkId);
        }
        else
        {
            recipients = new List<string>();
            if (intent.TargetCollectionPointAccountId.HasValue)
            {
                string? userId = await _context.CollectionPointAccounts
                    .AsNoTracking()
                    .Where(a => a.Id == intent.TargetCollectionPointAccountId.Value)
                    .Select(a => a.UserId)
                    .FirstOrDefaultAsync();
                if (!string.IsNullOrWhiteSpace(userId))
                {
                    recipients.Add(userId);
                }
            }
        }

        if (recipients.Count == 0)
        {
            return;
        }

        string title = "إثبات دفع شام كاش الذكي";
        string message =
            $"طلب {intent.PublicCode} بمبلغ {intent.ExpectedAmount:N0} ل.س من {(clientDisplayName ?? $"#{intent.ClientId}")} بانتظار المراجعة. رقم العملية: {intent.ProviderTxnId}.";

        await CreateNotificationsAsync(
            recipients,
            NotificationType.SmartPayProofSubmitted,
            title,
            message,
            $"SmartPayProofSubmitted:{intent.Id}",
            networkId);
    }

    public async Task NotifySmartPaySettledAsync(
        ClientPaymentIntent intent,
        string? clientDisplayName,
        int cyclesApplied,
        decimal allocatedToSubscription,
        decimal allocatedToWallet,
        DateTime? newExpirationDate)
    {
        string? userId = await _context.Users
            .AsNoTracking()
            .Where(u => u.ClientId == intent.ClientId)
            .Select(u => u.Id)
            .FirstOrDefaultAsync();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return;
        }

        string exp = newExpirationDate.HasValue
            ? newExpirationDate.Value.ToString("yyyy/MM/dd")
            : "—";
        string title = "تم اعتماد دفعة شام كاش";
        string message =
            $"تم استلام {intent.ConfirmedAmount ?? intent.ExpectedAmount:N0} ل.س (مرجع {intent.PublicCode} / عملية {intent.ProviderTxnId}). " +
            $"تجديد: {cyclesApplied} دورة ({allocatedToSubscription:N0} ل.س)، رصيد متبقٍ: {allocatedToWallet:N0} ل.س، الانتهاء: {exp}.";

        await CreateNotificationsAsync(
            [userId],
            NotificationType.SmartPaySettled,
            title,
            message,
            $"SmartPaySettled:{intent.Id}",
            intent.NetworkId);
        _ = clientDisplayName;
    }

    public async Task NotifySmartPayRejectedAsync(
        ClientPaymentIntent intent,
        string? clientDisplayName)
    {
        string? userId = await _context.Users
            .AsNoTracking()
            .Where(u => u.ClientId == intent.ClientId)
            .Select(u => u.Id)
            .FirstOrDefaultAsync();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return;
        }

        string reason = string.IsNullOrWhiteSpace(intent.AdminNotes)
            ? "بدون تفاصيل إضافية."
            : intent.AdminNotes.Trim();
        string title = "رفض طلب شام كاش الذكي";
        string message =
            $"تم رفض طلب الدفع {intent.PublicCode}. {reason}";

        await CreateNotificationsAsync(
            [userId],
            NotificationType.SmartPayRejected,
            title,
            message,
            $"SmartPayRejected:{intent.Id}",
            intent.NetworkId);
        _ = clientDisplayName;
    }

    public async Task NotifyMaintenanceInvoiceIssuedAsync(
        MaintenanceInvoice invoice,
        string? clientUserName,
        string? clientName)
    {
        List<string> recipients = new List<string>();
        string? userId = await _context.Users
            .AsNoTracking()
            .Where(u => u.ClientId == invoice.ClientId)
            .Select(u => u.Id)
            .FirstOrDefaultAsync();
        if (!string.IsNullOrWhiteSpace(userId))
        {
            recipients.Add(userId);
        }

        if (recipients.Count == 0)
        {
            return;
        }

        string title = "فاتورة صيانة جديدة";
        string message =
            $"تم إصدار فاتورة صيانة رقم #{invoice.Id} بمبلغ {invoice.GrossAmount:N0} ل.س على حساب {(clientName ?? clientUserName ?? $"#{invoice.ClientId}")}.";

        await CreateNotificationsAsync(
            recipients,
            NotificationType.MaintenanceInvoiceIssued,
            title,
            message,
            $"MaintenanceInvoiceIssued:{invoice.Id}",
            invoice.NetworkId);
    }

    public async Task NotifyMaintenanceInvoicePaidAsync(MaintenanceInvoice invoice)
    {
        List<string> recipients = await GetCompanyAdminRecipientsAsync(invoice.NetworkId);
        if (recipients.Count == 0)
        {
            return;
        }

        string title = "تم سداد فاتورة صيانة";
        string message =
            $"تم سداد فاتورة الصيانة #{invoice.Id} بمبلغ {invoice.GrossAmount:N0} ل.س (صافي الشركة {invoice.NetAmountToCompany:N0} ل.س).";

        await CreateNotificationsAsync(
            recipients,
            NotificationType.MaintenanceInvoicePaid,
            title,
            message,
            $"MaintenanceInvoicePaid:{invoice.Id}",
            invoice.NetworkId);
    }

    public async Task NotifyPasswordResetRequestedAsync(
        PasswordResetRequest request,
        string? requesterDisplayName,
        bool escalateToSystemAdmin)
    {
        int? networkId = request.User?.NetworkId;
        if (!networkId.HasValue && !string.IsNullOrWhiteSpace(request.UserId))
        {
            networkId = await _context.Users
                .AsNoTracking()
                .Where(u => u.Id == request.UserId)
                .Select(u => u.NetworkId)
                .FirstOrDefaultAsync();
        }

        List<string> recipients = escalateToSystemAdmin
            ? await GetSystemAdminRecipientsAsync()
            : await GetCompanyAdminRecipientsAsync(networkId);

        if (recipients.Count == 0)
        {
            _logger.LogWarning(
                "Password reset notification has no recipients. RequestId={RequestId} Escalate={Escalate} NetworkId={NetworkId}",
                request.Id,
                escalateToSystemAdmin,
                networkId);
            return;
        }

        string who = string.IsNullOrWhiteSpace(requesterDisplayName) ? request.Email : requesterDisplayName.Trim();
        string title = "طلب استعادة كلمة مرور";
        string message = escalateToSystemAdmin
            ? $"طلب استعادة كلمة مرور يحتاج مراجعة مدير النظام من: {who}."
            : $"طلب استعادة كلمة مرور من: {who}.";

        // تنبيهات مدير النظام عامة (بدون عزل شبكة) حتى تظهر دائماً في صندوقه.
        int? notificationNetworkId = escalateToSystemAdmin ? null : networkId;

        await CreateNotificationsAsync(
            recipients,
            NotificationType.PasswordResetRequested,
            title,
            message,
            $"PasswordResetRequested:{request.Id}",
            notificationNetworkId);

        _logger.LogInformation(
            "Password reset notification sent. RequestId={RequestId} Escalate={Escalate} Recipients={Count}",
            request.Id,
            escalateToSystemAdmin,
            recipients.Count);
    }

    private async Task<List<string>> GetCompanyAdminRecipientsAsync(int? networkId)
    {
        HashSet<string> recipients = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (networkId.HasValue)
        {
            string? managerUserId = await _context.Networks
                .AsNoTracking()
                .Where(n => n.Id == networkId.Value)
                .Select(n => n.ManagerUserId)
                .FirstOrDefaultAsync();

            if (!string.IsNullOrWhiteSpace(managerUserId))
            {
                recipients.Add(managerUserId);
            }
        }

        List<string> roleRecipients = await GetUserIdsByRoleAsync(RoleNames.NetworkAdministrator, networkId);
        foreach (string userId in roleRecipients)
        {
            recipients.Add(userId);
        }

        return recipients.ToList();
    }

    private Task<List<string>> GetSystemAdminRecipientsAsync()
    {
        return GetUserIdsByRoleAsync(RoleNames.SystemAdministrator, null);
    }

    private async Task<List<string>> GetSystemAdminFamilyRecipientsAsync()
    {
        HashSet<string> recipients = new(StringComparer.OrdinalIgnoreCase);
        foreach (string id in await GetUserIdsByRoleAsync(RoleNames.SystemAdministrator, null))
        {
            recipients.Add(id);
        }

        foreach (string id in await GetUserIdsByRoleAsync(RoleNames.SystemEmployee, null))
        {
            recipients.Add(id);
        }

        return recipients.ToList();
    }

    private async Task<List<string>> GetUserIdsByRoleAsync(string roleName, int? networkId)
    {
        string? roleId = await _context.Roles
            .AsNoTracking()
            .Where(r => r.Name == roleName)
            .Select(r => r.Id)
            .FirstOrDefaultAsync();

        if (string.IsNullOrWhiteSpace(roleId))
        {
            return new List<string>();
        }

        IQueryable<string> userIdsQuery = _context.UserRoles
            .AsNoTracking()
            .Where(ur => ur.RoleId == roleId)
            .Select(ur => ur.UserId)
            .Distinct();

        if (!networkId.HasValue)
        {
            return await userIdsQuery.ToListAsync();
        }

        return await _context.Users
            .AsNoTracking()
            .Where(u => u.NetworkId == networkId.Value)
            .Join(userIdsQuery, u => u.Id, id => id, (u, id) => id)
            .Distinct()
            .ToListAsync();
    }

    private async Task CreateNotificationsAsync(
        IEnumerable<string> recipientUserIds,
        NotificationType type,
        string title,
        string message,
        string keyPrefix,
        int? networkId,
        bool useStableKey = false)
    {
        DateTime now = DateTime.Now;
        List<string> recipients = recipientUserIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (recipients.Count == 0)
        {
            return;
        }

        List<(string UserId, string Key)> planned = recipients
            .Select(userId => (
                UserId: userId,
                Key: useStableKey
                    ? $"{keyPrefix}:{userId}"
                    : $"{keyPrefix}:{userId}:{Guid.NewGuid():N}"))
            .ToList();

        if (useStableKey)
        {
            List<string> keys = planned.Select(p => p.Key).ToList();
            HashSet<string> existing = (await _context.UserNotifications
                .AsNoTracking()
                .Where(n => keys.Contains(n.Key))
                .Select(n => n.Key)
                .ToListAsync()).ToHashSet(StringComparer.Ordinal);
            planned = planned.Where(p => !existing.Contains(p.Key)).ToList();
            if (planned.Count == 0)
            {
                return;
            }
        }

        List<UserNotification> rows = planned.Select(p => new UserNotification
        {
            Key = p.Key,
            UserId = p.UserId,
            NetworkId = networkId,
            Type = type,
            Title = title,
            Message = message,
            CreatedAt = now,
            IsRead = false
        }).ToList();

        _context.UserNotifications.AddRange(rows);
        await _context.SaveChangesAsync();

        _logger.LogInformation("Created {Count} notifications for {Type}", rows.Count, type);
    }
}
