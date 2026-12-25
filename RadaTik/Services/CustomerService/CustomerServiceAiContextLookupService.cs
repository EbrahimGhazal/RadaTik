using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Services.Clients;

namespace RadaTik.Services.CustomerService;

public sealed class CustomerServiceAiContextLookupService(
    ApplicationDbContext db,
    IClientListQueryService clientListQuery,
    ILogger<CustomerServiceAiContextLookupService> logger)
    : ICustomerServiceAiContextLookupService
{
    public async Task<string> BuildContextCardAsync(CustomerServiceConversation conv, CancellationToken ct = default)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"محادثة #{conv.Id} | القناة: {conv.Channel} | استباقية: {conv.IsProactive}");
        if (conv.Client == null)
        {
            sb.AppendLine("لم يُربط مشترك بعد.");
            sb.AppendLine($"هاتف التواصل: {conv.ContactPhone ?? "—"}");
            return sb.ToString();
        }

        Client client = conv.Client;
        sb.AppendLine($"المشترك: {client.Name} | المستخدم: {client.UserName} | جوال: {client.PhoneNumber ?? "—"}");
        sb.AppendLine($"الحساب: {(client.IsActive ? "نشط" : "معطّل")} | الباقة: {client.Profile?.Name ?? "—"}");
        sb.AppendLine($"انتهاء الاشتراك: {client.AccountExpirationDate?.ToString("yyyy/MM/dd") ?? "—"}");
        sb.AppendLine($"آخر ظهور: {ClientOfflineDuration.FormatArabicLabel(client.IsActive, false, client.LastSeenOnlineUtc)}");

        try
        {
            ClientLiveSessionInfo live = await clientListQuery.GetClientLiveSessionAsync(
                conv.NetworkId, client, forceRefresh: false, ct);
            if (live.Ready)
            {
                sb.AppendLine(live.IsConnected ? "الاتصال الآن: متصل" : "الاتصال الآن: غير متصل");
                string offline = ClientOfflineDuration.FormatArabicLabel(
                    client.IsActive, live.IsConnected, client.LastSeenOnlineUtc);
                if (!string.IsNullOrWhiteSpace(offline))
                {
                    sb.AppendLine($"مدة الانقطاع/الحالة: {offline}");
                }
            }
            else
            {
                sb.AppendLine("الاتصال الحي: غير متاح حالياً");
            }
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "live session for AI context failed");
            sb.AppendLine("الاتصال الحي: تعذر الفحص");
        }

        if (conv.LinkedMaintenanceRequestId.HasValue)
        {
            sb.AppendLine($"طلب صيانة مرتبط: #{conv.LinkedMaintenanceRequestId}");
        }

        if (conv.LinkedSpeedChangeRequestId.HasValue)
        {
            sb.AppendLine($"طلب سرعة مرتبط: #{conv.LinkedSpeedChangeRequestId}");
        }

        return sb.ToString();
    }

    public async Task<List<(string Role, string Content)>> LoadRecentHistoryAsync(
        int conversationId,
        CancellationToken ct = default)
    {
        List<CustomerServiceMessage> rows = await db.CustomerServiceMessages.AsNoTracking()
            .Where(m => m.ConversationId == conversationId
                        && (m.Author == CustomerServiceMessageAuthor.Customer
                            || m.Author == CustomerServiceMessageAuthor.Assistant
                            || m.Author == CustomerServiceMessageAuthor.Employee))
            .OrderByDescending(m => m.CreatedAtUtc)
            .Take(10)
            .ToListAsync(ct);

        rows.Reverse();
        List<(string, string)> history = [];
        foreach (CustomerServiceMessage m in rows)
        {
            string role = m.Author == CustomerServiceMessageAuthor.Assistant ? "assistant" : "user";
            history.Add((role, m.Body));
        }

        if (history.Count > 0 && history[^1].Item1 == "user")
        {
            history.RemoveAt(history.Count - 1);
        }

        return history;
    }
}
