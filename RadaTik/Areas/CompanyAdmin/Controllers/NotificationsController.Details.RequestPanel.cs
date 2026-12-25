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

    private async Task<NotificationRequestDetailsPanel?> ResolveRequestDetailsPanelAsync(
        UserNotification notification,
        NotificationTopUpRequestPanel? topUpRequest)
    {
        if (notification.Type == NotificationType.ClientWalletTopUpRequestSubmitted && topUpRequest != null)
        {
            List<NotificationDetailFact> facts =
            [
                new() { Label = "رقم الطلب", Value = $"#{topUpRequest.RequestId}" },
                new() { Label = "المبلغ", Value = topUpRequest.AmountText },
                new()
                {
                    Label = "طريقة التحويل",
                    Value = string.IsNullOrWhiteSpace(topUpRequest.PaymentMethodName)
                        ? "—"
                        : topUpRequest.PaymentMethodName!
                },
                new()
                {
                    Label = "الإشعار / المرجع",
                    Value = string.IsNullOrWhiteSpace(topUpRequest.ReferenceNumber)
                        ? "—"
                        : topUpRequest.ReferenceNumber!
                }
            ];
            if (!string.IsNullOrWhiteSpace(topUpRequest.Notes))
            {
                facts.Add(new NotificationDetailFact { Label = "ملاحظات", Value = topUpRequest.Notes! });
            }

            return new NotificationRequestDetailsPanel
            {
                Title = $"تفاصيل طلب التغذية #{topUpRequest.RequestId}",
                Facts = facts,
                ReceiptImagePath = topUpRequest.ReceiptImagePath,
                FullPageUrl = Url.Action("Index", "ClientWalletTopUpRequests", new { area = "CompanyAdmin" }),
                FullPageLabel = "فتح طلبات التغذية",
                IsPending = topUpRequest.IsPending
            };
        }

        if (notification.Type == NotificationType.SpeedChangeRequestSubmitted)
        {
            int? requestId = TryParseEntityId(notification.Key);
            if (requestId is not int id)
            {
                return null;
            }

            var row = await _context.SpeedChangeRequests
                .AsNoTracking()
                .Where(r => r.Id == id)
                .Select(r => new
                {
                    r.Id,
                    r.Status,
                    r.Reason,
                    r.PriceDifference,
                    ClientName = r.Client != null ? r.Client.Name : null,
                    ClientPhone = r.Client != null ? r.Client.PhoneNumber : null,
                    CurrentProfile = r.CurrentProfile != null ? r.CurrentProfile.Name : null,
                    RequestedProfile = r.RequestedProfile != null ? r.RequestedProfile.Name : null
                })
                .FirstOrDefaultAsync();

            if (row == null)
            {
                return null;
            }

            List<NotificationDetailFact> facts = new();
            facts.Add(new NotificationDetailFact { Label = "رقم الطلب", Value = $"#{row.Id}" });
            if (!string.IsNullOrWhiteSpace(row.ClientName))
            {
                facts.Add(new NotificationDetailFact { Label = "المشترك", Value = row.ClientName! });
            }

            if (!string.IsNullOrWhiteSpace(row.ClientPhone))
            {
                facts.Add(new NotificationDetailFact { Label = "رقم الجوال", Value = row.ClientPhone! });
            }

            facts.Add(new NotificationDetailFact
            {
                Label = "الباقة الحالية",
                Value = string.IsNullOrWhiteSpace(row.CurrentProfile) ? "—" : row.CurrentProfile!
            });
            facts.Add(new NotificationDetailFact
            {
                Label = "الباقة المطلوبة",
                Value = string.IsNullOrWhiteSpace(row.RequestedProfile) ? "—" : row.RequestedProfile!
            });
            if (row.PriceDifference.HasValue)
            {
                facts.Add(new NotificationDetailFact
                {
                    Label = "فرق السعر",
                    Value = $"{row.PriceDifference.Value:N0} ل.س"
                });
            }

            if (!string.IsNullOrWhiteSpace(row.Reason))
            {
                facts.Add(new NotificationDetailFact { Label = "السبب", Value = row.Reason! });
            }

            string? detailsUrl = Url.RouteUrl("networkManager-requestsManagement", new
            {
                action = "SpeedChangeRequestDetails",
                id = row.Id
            });

            return new NotificationRequestDetailsPanel
            {
                Title = $"تفاصيل طلب تغيير السرعة #{row.Id}",
                Facts = facts,
                FullPageUrl = detailsUrl,
                FullPageLabel = "فتح صفحة الطلب",
                IsPending = row.Status == SpeedChangeRequestStatus.Pending
            };
        }

        if (notification.Type == NotificationType.ClientTopUpSubmitted)
        {
            int? clientId = TryParseEntityId(notification.Key);
            List<NotificationDetailFact> facts = new();
            if (clientId is int cid)
            {
                var client = await _context.Clients
                    .AsNoTracking()
                    .Where(c => c.Id == cid)
                    .Select(c => new
                    {
                        c.Name,
                        c.PhoneNumber,
                        c.ResidenceAddress,
                        c.UserName,
                        c.Balance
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
                        cid);
                    facts.Add(new NotificationDetailFact
                    {
                        Label = "الرصيد الحالي",
                        Value = $"{client.Balance:N0} ل.س"
                    });
                }
            }

            string? clientUrl = clientId is int openId
                ? Url.RouteUrl("networkManager-clients", new { action = "Details", id = openId })
                : null;

            return new NotificationRequestDetailsPanel
            {
                Title = "تفاصيل تغذية الرصيد",
                Facts = facts,
                FullPageUrl = clientUrl,
                FullPageLabel = "فتح ملف المشترك",
                IsPending = false
            };
        }

        return null;
    }

    private async Task<int?> ResolveEmployeeApprovalRequestIdAsync(UserNotification notification)
    {
        string key = notification.Key ?? string.Empty;
        string[] parts = key.Split(':', StringSplitOptions.RemoveEmptyEntries);

        if (key.StartsWith("EmployeeApprovalPending:", StringComparison.OrdinalIgnoreCase) &&
            parts.Length >= 3 &&
            int.TryParse(parts[2], out int requestId) &&
            requestId > 0)
        {
            bool exists = await _context.NetworkServiceRequests
                .AsNoTracking()
                .AnyAsync(r => r.Id == requestId);
            return exists ? requestId : null;
        }

        if (key.StartsWith("EmployeeSectorCreatePending:", StringComparison.OrdinalIgnoreCase) &&
            parts.Length >= 2 &&
            int.TryParse(parts[1], out int sectorId) &&
            sectorId > 0)
        {
            return await _context.NetworkServiceRequests
                .AsNoTracking()
                .Where(r =>
                    r.Status == NetworkServiceRequestStatus.Pending &&
                    r.FeatureKey == FeatureKeys.Sectors &&
                    r.Notes != null &&
                    r.Notes.Contains($"SECTOR_CREATE_PENDING:{sectorId}"))
                .OrderByDescending(r => r.RequestedAt)
                .Select(r => (int?)r.Id)
                .FirstOrDefaultAsync();
        }

        return null;
    }
}
