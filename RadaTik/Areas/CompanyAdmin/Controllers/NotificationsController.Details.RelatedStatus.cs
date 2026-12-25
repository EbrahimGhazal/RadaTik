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

    private async Task<(string? Label, string Tone, string? Summary, List<NotificationDetailFact> Facts)> ResolveRelatedStatusAsync(
        UserNotification notification)
    {
        List<NotificationDetailFact> facts = new();
        int? entityId = TryParseEntityId(notification.Key);

        switch (notification.Type)
        {
            case NotificationType.SubscriptionExpiring:
                {
                    int? subscriptionId = notification.NetworkServiceSubscriptionId
                        ?? (notification.Key?.StartsWith("SubBillDue3d:", StringComparison.OrdinalIgnoreCase) == true
                            ? entityId
                            : null);

                    if (subscriptionId is int sid)
                    {
                        SubscriptionBillingNoticePreview? preview =
                            await SubscriptionBillingNoticeHelper.BuildPreviewAsync(_context, sid);
                        if (preview != null)
                        {
                            facts.AddRange(SubscriptionBillingNoticeHelper.ToFacts(preview));
                            string tone = preview.PricingFound &&
                                          preview.WalletBalanceSyp is decimal bal &&
                                          bal < preview.ChargeAmountSyp
                                ? "danger"
                                : "warn";
                            return (
                                "قرب استحقاق التجديد",
                                tone,
                                preview.DetailedSummary,
                                facts);
                        }
                    }

                    return (
                        "قرب استحقاق رسم خدمة",
                        "warn",
                        "سيُخصم رسم تجديد الاشتراك من محفظة الشركة عند حلول التاريخ. راجع المحفظة ورصيدك.",
                        facts);
                }
            case NotificationType.MaintenanceRequestSubmitted:
                {
                    if (entityId is int requestId)
                    {
                        var row = await _context.MaintenanceRequests
                            .AsNoTracking()
                            .Where(r => r.Id == requestId)
                            .Select(r => new { r.Id, r.Status, r.ClientId, ClientName = r.Client != null ? r.Client.Name : null })
                            .FirstOrDefaultAsync();
                        if (row != null)
                        {
                            facts.Add(new NotificationDetailFact { Label = "رقم الطلب", Value = $"#{row.Id}" });
                            if (!string.IsNullOrWhiteSpace(row.ClientName))
                            {
                                facts.Add(new NotificationDetailFact { Label = "المشترك", Value = row.ClientName });
                            }

                            return (MaintenanceStatusLabel(row.Status), MaintenanceStatusTone(row.Status),
                                "حالة طلب الصيانة المرتبطة بهذا التنبيه.", facts);
                        }
                    }

                    return ("تعذّر العثور على الطلب", "warn", "قد يكون الطلب قد حُذف أو أُغلق.", facts);
                }
            case NotificationType.SpeedChangeRequestSubmitted:
                {
                    if (entityId is int requestId)
                    {
                        var row = await _context.SpeedChangeRequests
                            .AsNoTracking()
                            .Where(r => r.Id == requestId)
                            .Select(r => new { r.Id, r.Status, ClientName = r.Client != null ? r.Client.Name : null })
                            .FirstOrDefaultAsync();
                        if (row != null)
                        {
                            facts.Add(new NotificationDetailFact { Label = "رقم الطلب", Value = $"#{row.Id}" });
                            if (!string.IsNullOrWhiteSpace(row.ClientName))
                            {
                                facts.Add(new NotificationDetailFact { Label = "المشترك", Value = row.ClientName });
                            }

                            return (SpeedStatusLabel(row.Status), SpeedStatusTone(row.Status),
                                "حالة طلب تغيير السرعة المرتبطة بهذا التنبيه.", facts);
                        }
                    }

                    return ("تعذّر العثور على الطلب", "warn", "قد يكون الطلب قد حُذف أو أُغلق.", facts);
                }
            case NotificationType.ClientWalletTopUpRequestSubmitted:
                {
                    if (entityId is int requestId)
                    {
                        var row = await _context.ClientWalletTopUpRequests
                            .AsNoTracking()
                            .Where(r => r.Id == requestId)
                            .Select(r => new
                            {
                                r.Id,
                                r.Status,
                                r.Amount,
                                r.ClientId,
                                ClientName = r.Client != null ? r.Client.Name : null,
                                ClientPhone = r.Client != null ? r.Client.PhoneNumber : null,
                                ClientResidence = r.Client != null ? r.Client.ResidenceAddress : null,
                                ClientAccount = r.Client != null ? r.Client.UserName : null
                            })
                            .FirstOrDefaultAsync();
                        if (row != null)
                        {
                            facts.Add(new NotificationDetailFact { Label = "رقم الطلب", Value = $"#{row.Id}" });
                            facts.Add(new NotificationDetailFact { Label = "المبلغ", Value = $"{row.Amount:N0} ل.س" });
                            AppendClientBasicFacts(
                                facts,
                                row.ClientName,
                                row.ClientPhone,
                                row.ClientResidence,
                                row.ClientAccount,
                                row.ClientId);

                            string summary = row.Status == ClientWalletTopUpRequestStatus.Pending
                                ? "راجع بيانات المشترك وتفاصيل الطلب ثم أضف الرصيد أو ارفضه."
                                : "حالة طلب تغذية محفظة المشترك.";

                            return (WalletTopUpStatusLabel(row.Status), WalletTopUpStatusTone(row.Status),
                                summary, facts);
                        }
                    }

                    return ("تعذّر العثور على الطلب", "warn", "قد يكون الطلب قد حُذف أو أُغلق.", facts);
                }
            case NotificationType.CollectionPointTopUpRequestSubmitted:
                {
                    if (entityId is int requestId)
                    {
                        var row = await _context.CollectionPointTopUpRequests
                            .AsNoTracking()
                            .Where(r => r.Id == requestId)
                            .Select(r => new { r.Id, r.Status, r.Amount })
                            .FirstOrDefaultAsync();
                        if (row != null)
                        {
                            facts.Add(new NotificationDetailFact { Label = "رقم الطلب", Value = $"#{row.Id}" });
                            facts.Add(new NotificationDetailFact { Label = "المبلغ", Value = row.Amount.ToString("N0") });
                            return (CollectionTopUpStatusLabel(row.Status), CollectionTopUpStatusTone(row.Status),
                                "حالة طلب تغذية نقطة التحصيل.", facts);
                        }
                    }

                    return ("تعذّر العثور على الطلب", "warn", null, facts);
                }
            case NotificationType.ClientTopUpSubmitted:
                {
                    if (entityId is int clientId)
                    {
                        var client = await _context.Clients
                            .AsNoTracking()
                            .Where(c => c.Id == clientId)
                            .Select(c => new
                            {
                                c.Name,
                                c.PhoneNumber,
                                c.ResidenceAddress,
                                c.UserName
                            })
                            .FirstOrDefaultAsync();
                        if (client != null)
                        {
                            AppendClientBasicFacts(
                                facts,
                                client.Name,
                                client.PhoneNumber,
                                client.ResidenceAddress,
                                client.UserName,
                                clientId);
                            return ("مشترك موجود", "ok", "يمكنك مراجعة ملف المشترك من الزر أدناه.", facts);
                        }
                    }

                    return ("تعذّر العثور على المشترك", "warn", null, facts);
                }
            case NotificationType.TrafficThresholdExceeded:
                {
                    int? serverId = TryParseTrafficThresholdServerId(notification.Key);
                    if (serverId is int sid)
                    {
                        string? serverName = await _context.MikroTikServers
                            .AsNoTracking()
                            .Where(s => s.Id == sid)
                            .Select(s => s.Name)
                            .FirstOrDefaultAsync();
                        facts.Add(new NotificationDetailFact { Label = "الخادم", Value = serverName ?? $"#{sid}" });
                        return ("تنبيه ترافك", "danger", "راجع لوحة مراقبة الترافك لهذا الخادم.", facts);
                    }

                    return ("تنبيه ترافك", "danger", "راجع لوحة مراقبة الترافك.", facts);
                }
            case NotificationType.PasswordResetRequested:
                {
                    if (entityId is int requestId)
                    {
                        var row = await _context.PasswordResetRequests
                            .AsNoTracking()
                            .Where(r => r.Id == requestId)
                            .Select(r => new
                            {
                                r.Id,
                                r.Status,
                                r.Email,
                                UserName = r.User != null ? (r.User.FullName ?? r.User.UserName) : null
                            })
                            .FirstOrDefaultAsync();
                        if (row != null)
                        {
                            facts.Add(new NotificationDetailFact { Label = "رقم الطلب", Value = $"#{row.Id}" });
                            if (!string.IsNullOrWhiteSpace(row.UserName))
                            {
                                facts.Add(new NotificationDetailFact { Label = "المستخدم", Value = row.UserName! });
                            }

                            if (!string.IsNullOrWhiteSpace(row.Email))
                            {
                                facts.Add(new NotificationDetailFact { Label = "البريد / الحساب", Value = row.Email });
                            }

                            return (PasswordResetStatusLabel(row.Status), PasswordResetStatusTone(row.Status),
                                "افتح صفحة إعادة التعيين لتعيين كلمة مرور جديدة أو رفض الطلب.", facts);
                        }
                    }

                    return ("تعذّر العثور على الطلب", "warn", "قد يكون الطلب قد حُذف أو أُغلق.", facts);
                }
            default:
                return ("إشعار تشغيلي", "info", "لا توجد حالة مرتبطة إضافية لهذا النوع.", facts);
        }
    }

    private static string PasswordResetStatusLabel(PasswordResetStatus status) => status switch
    {
        PasswordResetStatus.Pending => "قيد الانتظار",
        PasswordResetStatus.Completed => "مكتمل",
        PasswordResetStatus.Cancelled => "ملغي",
        PasswordResetStatus.CodeSent => "أُرسل الرمز",
        PasswordResetStatus.Verified => "تم التحقق",
        PasswordResetStatus.Expired => "منتهٍ",
        _ => status.ToString()
    };

    private static string PasswordResetStatusTone(PasswordResetStatus status) => status switch
    {
        PasswordResetStatus.Completed => "ok",
        PasswordResetStatus.Cancelled or PasswordResetStatus.Expired => "danger",
        PasswordResetStatus.Pending or PasswordResetStatus.CodeSent or PasswordResetStatus.Verified => "warn",
        _ => "info"
    };

    private static string MaintenanceStatusLabel(MaintenanceRequestStatus status) => status switch
    {
        MaintenanceRequestStatus.Pending => "في انتظار المراجعة",
        MaintenanceRequestStatus.Accepted => "مقبول",
        MaintenanceRequestStatus.InProgress => "قيد التنفيذ",
        MaintenanceRequestStatus.Completed => "مكتمل",
        MaintenanceRequestStatus.Rejected => "مرفوض",
        MaintenanceRequestStatus.Cancelled => "ملغي",
        _ => status.ToString()
    };

    private static string MaintenanceStatusTone(MaintenanceRequestStatus status) => status switch
    {
        MaintenanceRequestStatus.Completed => "ok",
        MaintenanceRequestStatus.Rejected or MaintenanceRequestStatus.Cancelled => "danger",
        MaintenanceRequestStatus.InProgress or MaintenanceRequestStatus.Accepted => "info",
        _ => "warn"
    };

    private static string SpeedStatusLabel(SpeedChangeRequestStatus status) => status switch
    {
        SpeedChangeRequestStatus.Pending => "في انتظار المراجعة",
        SpeedChangeRequestStatus.Approved => "تمت الموافقة",
        SpeedChangeRequestStatus.Implemented => "تم التنفيذ",
        SpeedChangeRequestStatus.Rejected => "مرفوض",
        SpeedChangeRequestStatus.Cancelled => "ملغي",
        _ => status.ToString()
    };

    private static string SpeedStatusTone(SpeedChangeRequestStatus status) => status switch
    {
        SpeedChangeRequestStatus.Implemented or SpeedChangeRequestStatus.Approved => "ok",
        SpeedChangeRequestStatus.Rejected or SpeedChangeRequestStatus.Cancelled => "danger",
        _ => "warn"
    };

    private static void AppendClientBasicFacts(
        List<NotificationDetailFact> facts,
        string? name,
        string? phone,
        string? residence,
        string? account,
        int? clientId = null)
    {
        if (!string.IsNullOrWhiteSpace(name))
        {
            facts.Add(new NotificationDetailFact { Label = "الاسم", Value = name });
        }

        if (clientId is int id)
        {
            facts.Add(new NotificationDetailFact { Label = "رقم المشترك", Value = $"#{id}" });
        }

        if (!string.IsNullOrWhiteSpace(phone))
        {
            facts.Add(new NotificationDetailFact { Label = "رقم الجوال", Value = phone });
        }

        if (!string.IsNullOrWhiteSpace(residence))
        {
            facts.Add(new NotificationDetailFact { Label = "السكن", Value = residence });
        }
        else if (!string.IsNullOrWhiteSpace(account))
        {
            facts.Add(new NotificationDetailFact { Label = "الحساب", Value = account });
        }
    }

    private static string WalletTopUpStatusLabel(ClientWalletTopUpRequestStatus status) => status switch
    {
        ClientWalletTopUpRequestStatus.Pending => "قيد الانتظار",
        ClientWalletTopUpRequestStatus.Approved => "مقبول",
        ClientWalletTopUpRequestStatus.Rejected => "مرفوض",
        ClientWalletTopUpRequestStatus.Cancelled => "ملغي",
        _ => status.ToString()
    };

    private static string WalletTopUpStatusTone(ClientWalletTopUpRequestStatus status) => status switch
    {
        ClientWalletTopUpRequestStatus.Approved => "ok",
        ClientWalletTopUpRequestStatus.Rejected or ClientWalletTopUpRequestStatus.Cancelled => "danger",
        _ => "warn"
    };

    private static string CollectionTopUpStatusLabel(CollectionPointTopUpStatus status) => status switch
    {
        CollectionPointTopUpStatus.Pending => "قيد الانتظار",
        CollectionPointTopUpStatus.Approved => "مقبول",
        CollectionPointTopUpStatus.Rejected => "مرفوض",
        CollectionPointTopUpStatus.Cancelled => "ملغي",
        _ => status.ToString()
    };

    private static string CollectionTopUpStatusTone(CollectionPointTopUpStatus status) => status switch
    {
        CollectionPointTopUpStatus.Approved => "ok",
        CollectionPointTopUpStatus.Rejected or CollectionPointTopUpStatus.Cancelled => "danger",
        _ => "warn"
    };

    private static int? TryParseEntityId(string? key)
    {
        string[] parts = (key ?? string.Empty).Split(':', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            return null;
        }

        return int.TryParse(parts[1], out int id) ? id : null;
    }

    private static int? TryParseTrafficThresholdServerId(string? key)
    {
        if (string.IsNullOrWhiteSpace(key) ||
            !key.StartsWith("traffic-thresh:", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string[] parts = key.Split(':', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 2 && int.TryParse(parts[1], out int serverId) && serverId > 0)
        {
            return serverId;
        }

        return null;
    }
}
