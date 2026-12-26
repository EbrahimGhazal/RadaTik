using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using global::RadaTik.Data;
using global::RadaTik.Helpers;
using global::RadaTik.Models;
using global::RadaTik.Security;
using global::RadaTik.Services.Notifications;

namespace RadaTik.Areas.CompanyAdmin.Controllers;

public partial class NotificationsController
{
    [HttpGet]
    public async Task<IActionResult> Details(int id, string? returnUrl = null)
    {
        ViewData["Title"] = "تفاصيل التنبيه";
        ViewData["ReturnUrl"] = !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? returnUrl
            : Url.RouteUrl("networkManager-notifications") ?? "/networkManager/notifications";

        ApplicationUser? user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction("Login", "Account", new { area = "" });
        }

        UserNotification? row = await _inbox.GetOwnedAsync(user.Id, id);
        if (row == null)
        {
            return NotFound();
        }

        await _inbox.MarkReadIfUnreadAsync(row);

        // طلبات موافقة الموظف (مشترك / لاقط / مرسل): افتح تقرير الاعتماد مباشرة.
        if (!string.IsNullOrWhiteSpace(row.Key) &&
            (row.Key.StartsWith("EmployeeApprovalPending:", StringComparison.OrdinalIgnoreCase) ||
             row.Key.StartsWith("EmployeeSectorCreatePending:", StringComparison.OrdinalIgnoreCase)))
        {
            int? approvalRequestId = await ResolveEmployeeApprovalRequestIdAsync(row);
            if (approvalRequestId.HasValue)
            {
                return RedirectToAction(
                    "Details",
                    "EmployeeServiceApprovals",
                    new { area = "CompanyAdmin", id = approvalRequestId.Value });
            }

            return RedirectToAction("Index", "EmployeeServiceApprovals", new { area = "CompanyAdmin" });
        }

        // طلب استعادة كلمة المرور: افتح صفحة إعادة التعيين مع فتح نموذج الطلب مباشرة.
        if (row.Type == NotificationType.PasswordResetRequested)
        {
            int? resetRequestId = TryParseEntityId(row.Key);
            return RedirectToRoute(
                "networkManager-joinRequests-passwordResets",
                new
                {
                    action = "PasswordResets",
                    openRequest = resetRequestId
                });
        }

        DateTime utcNow = DateTime.UtcNow;
        string? targetUrl = await ResolveNotificationTargetUrlAsync(row);
        (string? statusLabel, string statusTone, string? summary, List<NotificationDetailFact> facts) =
            await ResolveRelatedStatusAsync(row);
        NotificationAcceptRejectCapabilities capabilities =
            await _requestDecision.ResolveAcceptRejectCapabilitiesAsync(row, User);
        NotificationTopUpRequestPanel? topUpRequest = await ResolveTopUpRequestPanelAsync(row);
        NotificationRequestDetailsPanel? requestDetails = await ResolveRequestDetailsPanelAsync(row, topUpRequest);

        bool showActionTriad = row.Type is
            NotificationType.ClientWalletTopUpRequestSubmitted or
            NotificationType.ClientTopUpSubmitted or
            NotificationType.SpeedChangeRequestSubmitted or
            NotificationType.ClientJoinRequestSubmitted or
            NotificationType.EmployeeJoinRequestSubmitted or
            NotificationType.JoinRequestSubmitted;

        string displayTitle = row.Title;
        string displayMessage = row.Message;
        if (row.Type == NotificationType.SubscriptionExpiring)
        {
            SubscriptionBillingNoticePreview? billingPreview = await TryResolveSubscriptionBillingPreviewAsync(row);
            if (billingPreview != null)
            {
                displayTitle = $"تنبيه: قرب استحقاق «{billingPreview.ServiceName}»";
                displayMessage = billingPreview.ShortMessage;
            }
        }

        NotificationDetailViewModel model = new()
        {
            Id = row.Id,
            Title = displayTitle,
            Message = displayMessage,
            TypeLabel = NotificationInbox.TypeLabel(row.Type),
            Icon = NotificationInbox.TypeIcon(row.Type),
            Tone = NotificationInbox.TypeTone(row.Type),
            IsRead = row.IsRead,
            CreatedText = NotificationInbox.FormatWhen(row.CreatedAt, utcNow),
            CreatedExact = NotificationInbox.FormatExact(row.CreatedAt),
            ReadText = row.ReadAt is DateTime readAt
                ? NotificationInbox.FormatExact(readAt)
                : null,
            TargetUrl = !string.IsNullOrWhiteSpace(targetUrl) && Url.IsLocalUrl(targetUrl) ? targetUrl : null,
            TargetActionLabel = ResolveTargetActionLabel(row.Type),
            RelatedStatusLabel = statusLabel,
            RelatedStatusTone = statusTone,
            RelatedSummary = summary,
            Facts = facts,
            CanAcceptRequest = capabilities.CanAccept,
            CanRejectRequest = capabilities.CanReject,
            AcceptConfirmMessage = capabilities.Confirm,
            AcceptActionLabel = capabilities.AcceptLabel,
            RejectActionLabel = capabilities.RejectLabel,
            DetailsActionLabel = "تفاصيل",
            ShowActionTriad = showActionTriad,
            RequiresRejectReason = row.Type == NotificationType.SpeedChangeRequestSubmitted,
            TopUpRequest = topUpRequest,
            RequestDetails = requestDetails,
            MessageHtml = await ResolveMessageHtmlAsync(row, facts, displayMessage)
        };

        return View(model);
    }

    private async Task<SubscriptionBillingNoticePreview?> TryResolveSubscriptionBillingPreviewAsync(UserNotification row)
    {
        int? subscriptionId = row.NetworkServiceSubscriptionId
            ?? (row.Key?.StartsWith("SubBillDue3d:", StringComparison.OrdinalIgnoreCase) == true
                ? NotificationInbox.TryParseEntityId(row.Key)
                : null);
        if (subscriptionId is not int sid)
        {
            return null;
        }

        return await SubscriptionBillingNoticeHelper.BuildPreviewAsync(_context, sid);
    }

    private async Task<string?> ResolveMessageHtmlAsync(
        UserNotification row,
        IReadOnlyList<NotificationDetailFact> facts,
        string? overrideMessage = null)
    {
        string message = overrideMessage ?? row.Message;
        string? clientName = facts
            .FirstOrDefault(f => f.Label is "الاسم" or "المشترك")
            ?.Value;

        if (row.Type == NotificationType.ClientTopUpSubmitted && string.IsNullOrWhiteSpace(clientName))
        {
            int? clientId = NotificationInbox.TryParseEntityId(row.Key);
            if (clientId is int cid)
            {
                clientName = await _context.Clients
                    .AsNoTracking()
                    .Where(c => c.Id == cid)
                    .Select(c => c.Name)
                    .FirstOrDefaultAsync();
            }
        }

        string? serviceName = row.Type == NotificationType.SubscriptionExpiring
            ? facts.FirstOrDefault(f => f.Label == "الخدمة")?.Value
            : null;

        return NotificationInbox.HighlightMessageHtml(message, clientName ?? serviceName);
    }

    private async Task<string?> ResolveNotificationTargetUrlAsync(UserNotification notification)
    {
        if (!string.IsNullOrWhiteSpace(notification.Key) &&
            (notification.Key.StartsWith("EmployeeSectorCreatePending:", StringComparison.OrdinalIgnoreCase) ||
             notification.Key.StartsWith("EmployeeApprovalPending:", StringComparison.OrdinalIgnoreCase)))
        {
            int? approvalRequestId = await ResolveEmployeeApprovalRequestIdAsync(notification);
            if (approvalRequestId.HasValue)
            {
                return Url.Action("Details", "EmployeeServiceApprovals", new { area = "CompanyAdmin", id = approvalRequestId.Value });
            }

            return Url.Action("Index", "EmployeeServiceApprovals", new { area = "CompanyAdmin" });
        }

        switch (notification.Type)
        {
            case NotificationType.SubscriptionExpiring:
                return Url.RouteUrl("networkManager-wallet-index")
                    ?? Url.RouteUrl("networkManager-features");
            case NotificationType.SmartPayProofSubmitted:
                {
                    int? intentId = TryParseEntityId(notification.Key);
                    return Url.RouteUrl(
                        "networkManager-sham-cash",
                        new
                        {
                            action = "Index",
                            status = ClientPaymentIntentStatus.AwaitingReview,
                            focus = intentId
                        });
                }
            case NotificationType.SmartPaySettled:
            case NotificationType.SmartPayRejected:
                return Url.RouteUrl("networkManager-sham-cash", new { action = "Index" });
            case NotificationType.MaintenanceRequestSubmitted:
                return Url.RouteUrl("networkManager-requestsManagement", new { action = "MaintenanceRequests" });
            case NotificationType.SpeedChangeRequestSubmitted:
                {
                    // محاولة إيجاد رقم العميل من خلال رقم الطلب المخزن في مفتاح الإشعار
                    // تنسيق المفتاح من خدمة الإشعارات: "SpeedChangeRequestSubmitted:{request.Id}"
                    try
                    {
                        string[] parts = (notification.Key ?? string.Empty).Split(':', StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length >= 2 && int.TryParse(parts[1], out int parsedRequestId))
                        {
                            // الانتقال المفضل: تفاصيل طلب تغيير السرعة مباشرة
                            return Url.RouteUrl("networkManager-requestsManagement", new
                            {
                                action = "SpeedChangeRequestDetails",
                                id = parsedRequestId
                            });
                        }
                    }
                    catch
                    {
                        // نتجاهل أي خطأ في التحليل ونستخدم المسار الاحتياطي
                    }

                    // في حال لم نتمكن من تحديد العميل، نعود إلى صفحة إدارة طلبات تغيير السرعة
                    return Url.RouteUrl("networkManager-requestsManagement", new { action = "SpeedChangeRequests" });
                }
            case NotificationType.ClientTopUpSubmitted:
                {
                    int? clientId = TryParseEntityId(notification.Key);
                    if (clientId.HasValue)
                    {
                        return Url.RouteUrl("networkManager-clients", new { action = "Details", id = clientId.Value });
                    }

                    return Url.RouteUrl("networkManager-clients", new { action = "Index" });
                }
            case NotificationType.ClientJoinRequestSubmitted:
                return Url.RouteUrl("company-join-requests", new { action = "Index", type = "Client" });
            case NotificationType.EmployeeJoinRequestSubmitted:
                return Url.RouteUrl("company-join-requests", new { action = "Index", type = "Employee" });
            case NotificationType.JoinRequestSubmitted:
                {
                    int? joinId = TryParseEntityId(notification.Key);
                    return joinId.HasValue
                        ? Url.RouteUrl("systemAdmin-joinRequests", new { action = "Details", id = joinId.Value })
                        : Url.RouteUrl("systemAdmin-joinRequests");
                }
            case NotificationType.PasswordResetRequested:
                {
                    int? resetRequestId = TryParseEntityId(notification.Key);
                    return Url.RouteUrl(
                        "networkManager-joinRequests-passwordResets",
                        new
                        {
                            action = "PasswordResets",
                            openRequest = resetRequestId
                        });
                }
            case NotificationType.CollectionPointTopUpRequestSubmitted:
                return Url.RouteUrl("systemAdmin-fundingRequests", new { tab = "collectionPoints" });
            case NotificationType.ClientWalletTopUpRequestSubmitted:
                {
                    int? requestId = TryParseEntityId(notification.Key);
                    if (requestId.HasValue)
                    {
                        int? clientId = await _context.ClientWalletTopUpRequests
                            .AsNoTracking()
                            .Where(r => r.Id == requestId.Value)
                            .Select(r => (int?)r.ClientId)
                            .FirstOrDefaultAsync();

                        if (clientId.HasValue)
                        {
                            return Url.RouteUrl("networkManager-clients", new { action = "Details", id = clientId.Value });
                        }
                    }

                    return Url.RouteUrl("networkManager-clients", new { action = "Index" });
                }
            case NotificationType.MaintenanceInvoiceIssued:
                {
                    int? invoiceId = TryParseEntityId(notification.Key);
                    if (invoiceId.HasValue)
                    {
                        return Url.RouteUrl("clientPortal-actions", new { action = "MaintenanceInvoices", id = invoiceId.Value });
                    }

                    return Url.RouteUrl("clientPortal-actions", new { action = "MaintenanceInvoices" });
                }
            case NotificationType.MaintenanceInvoicePaid:
                return Url.RouteUrl("networkManager-requestsManagement", new { action = "MaintenanceRequests" });
            case NotificationType.ErpTaskAssigned:
                return Url.RouteUrl("employee-my-tasks");
            case NotificationType.ErpRewardPenaltyPending:
                return Url.RouteUrl("networkManager-erp-rewards");
            case NotificationType.ErpRewardPenaltyReviewed:
                return Url.RouteUrl("employee-my-payroll");
            case NotificationType.TrafficThresholdExceeded:
                {
                    int? serverId = TryParseTrafficThresholdServerId(notification.Key);
                    if (serverId.HasValue)
                    {
                        return Url.RouteUrl("networkManager-mikrotik-traffic", new
                        {
                            action = "Index",
                            serverId = serverId.Value
                        });
                    }

                    return Url.RouteUrl("networkManager-mikrotik-traffic");
                }
            default:
                return Url.RouteUrl("networkManager-notifications");
        }
    }

    private static string ResolveTargetActionLabel(NotificationType type) => type switch
    {
        NotificationType.MaintenanceRequestSubmitted => "فتح طلب الصيانة",
        NotificationType.SpeedChangeRequestSubmitted => "فتح طلب السرعة",
        NotificationType.SubscriptionExpiring => "فتح المحفظة",
        NotificationType.ClientTopUpSubmitted
            or NotificationType.ClientWalletTopUpRequestSubmitted => "فتح ملف المشترك",
        NotificationType.CollectionPointTopUpRequestSubmitted => "فتح طلبات التمويل",
        NotificationType.TrafficThresholdExceeded => "فتح مراقبة الترافك",
        NotificationType.ErpRewardPenaltyPending => "فتح المكافآت والعقوبات",
        NotificationType.ErpTaskAssigned => "فتح المهام",
        NotificationType.PasswordResetRequested => "إعادة تعيين كلمة المرور",
        NotificationType.ClientJoinRequestSubmitted
            or NotificationType.EmployeeJoinRequestSubmitted
            or NotificationType.JoinRequestSubmitted => "فتح طلب الانضمام",
        NotificationType.SmartPayProofSubmitted => "فتح طلبات شام كاش للاعتماد",
        NotificationType.SmartPaySettled
            or NotificationType.SmartPayRejected => "فتح سجل شام كاش",
        _ => "عرض تقرير الاعتماد"
    };

    private async Task<NotificationTopUpRequestPanel?> ResolveTopUpRequestPanelAsync(UserNotification notification)
    {
        if (notification.Type != NotificationType.ClientWalletTopUpRequestSubmitted)
        {
            return null;
        }

        int? requestId = TryParseEntityId(notification.Key);
        if (requestId is not int id)
        {
            return null;
        }

        var row = await _context.ClientWalletTopUpRequests
            .AsNoTracking()
            .Where(r => r.Id == id)
            .Select(r => new
            {
                r.Id,
                r.Amount,
                r.ReferenceNumber,
                r.ReceiptImagePath,
                r.Notes,
                r.Status,
                PaymentMethodName = r.PaymentMethod != null ? r.PaymentMethod.Name : null
            })
            .FirstOrDefaultAsync();

        if (row == null)
        {
            return null;
        }

        return new NotificationTopUpRequestPanel
        {
            RequestId = row.Id,
            AmountText = $"{row.Amount:N0} ل.س",
            PaymentMethodName = row.PaymentMethodName,
            ReferenceNumber = row.ReferenceNumber,
            ReceiptImagePath = row.ReceiptImagePath,
            Notes = row.Notes,
            IsPending = row.Status == ClientWalletTopUpRequestStatus.Pending
        };
    }
}
