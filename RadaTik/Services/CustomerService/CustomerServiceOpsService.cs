using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Security;

namespace RadaTik.Services.CustomerService;

public sealed class CustomerServiceOpsService(
    ApplicationDbContext db,
    RenewalReminderOutboundService outbound,
    ICustomerServiceAiEmployeeService aiEmployee,
    ICustomerServiceAiWorkforceService workforce,
    ICustomerServiceAiCurriculumTrainingService curriculumTraining,
    ILogger<CustomerServiceOpsService> logger)
    : ICustomerServiceOpsService
{
    public async Task<NetworkCustomerServiceSettings> GetOrCreateSettingsAsync(
        int selectedNetworkId,
        CancellationToken ct = default)
    {
        int companyId = await ResolveCompanyNetworkIdAsync(selectedNetworkId, ct);
        NetworkCustomerServiceSettings? row = await db.NetworkCustomerServiceSettings
            .FirstOrDefaultAsync(s => s.NetworkId == companyId, ct);
        if (row != null)
        {
            return row;
        }

        row = new NetworkCustomerServiceSettings
        {
            NetworkId = companyId,
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        };
        db.NetworkCustomerServiceSettings.Add(row);
        await db.SaveChangesAsync(ct);
        return row;
    }

    public async Task SaveSettingsAsync(
        int selectedNetworkId,
        NetworkCustomerServiceSettings input,
        CancellationToken ct = default)
    {
        NetworkCustomerServiceSettings row = await GetOrCreateSettingsAsync(selectedNetworkId, ct);
        row.ProactiveOfflineEnabled = input.ProactiveOfflineEnabled;
        row.OfflineThresholdValue = Math.Clamp(input.OfflineThresholdValue, 1, 720);
        row.OfflineThresholdUnit = input.OfflineThresholdUnit is OfflineThresholdUnit.Hour
            or OfflineThresholdUnit.Day or OfflineThresholdUnit.Month
            ? input.OfflineThresholdUnit
            : OfflineThresholdUnit.Hour;
        row.OfflineThresholdDays = OfflineOutreachThreshold.SyncLegacyDays(
            row.OfflineThresholdValue, row.OfflineThresholdUnit);
        row.OfflineOutreachStartLocal = Math.Clamp(input.OfflineOutreachStartLocal, 0, 23);
        row.OfflineOutreachEndLocal = Math.Clamp(input.OfflineOutreachEndLocal, 0, 23);
        row.CreateConversationOnOffline = input.CreateConversationOnOffline;
        row.NotifyStaffOnOffline = input.NotifyStaffOnOffline;
        row.NotifyClientOnOffline = input.NotifyClientOnOffline;
        row.DailySummaryEnabled = input.DailySummaryEnabled;
        row.DailySummaryHourLocal = Math.Clamp(input.DailySummaryHourLocal, 0, 23);
        row.DailySummaryMinuteLocal = Math.Clamp(input.DailySummaryMinuteLocal, 0, 59);
        row.OutboundTelegramEnabled = input.OutboundTelegramEnabled;
        row.OutboundWhatsAppEnabled = input.OutboundWhatsAppEnabled;
        row.AiEmployeeEnabled = input.AiEmployeeEnabled;
        row.AiAutoReplyOnChannels = input.AiAutoReplyOnChannels;
        row.AiDisplayName = string.IsNullOrWhiteSpace(input.AiDisplayName)
            ? "موظف خدمة العملاء"
            : Truncate(input.AiDisplayName.Trim(), 80);
        row.AiGender = input.AiGender is AiEmployeeGender.Male or AiEmployeeGender.Female
            ? input.AiGender
            : AiEmployeeGender.Female;
        row.AiWhatsAppFromNumber = string.IsNullOrWhiteSpace(input.AiWhatsAppFromNumber)
            ? null
            : Truncate(DigitsOnly(input.AiWhatsAppFromNumber), 32);
        row.AiVoiceRepliesEnabled = input.AiVoiceRepliesEnabled;
        row.AiVoiceChatEnabled = input.AiVoiceChatEnabled;
        if (!string.IsNullOrWhiteSpace(input.AiApiKey) && !input.AiApiKey.Contains('•', StringComparison.Ordinal))
        {
            row.AiApiKey = Truncate(input.AiApiKey.Trim(), 1024);
        }

        row.AiApiBaseUrl = string.IsNullOrWhiteSpace(input.AiApiBaseUrl)
            ? null
            : Truncate(input.AiApiBaseUrl.Trim(), 300);
        row.AiModel = string.IsNullOrWhiteSpace(input.AiModel)
            ? null
            : Truncate(input.AiModel.Trim(), 80);
        row.AiDraftModeEnabled = input.AiDraftModeEnabled;
        row.AiAfterHoursOnlyAutoReply = input.AiAfterHoursOnlyAutoReply;
        row.AiBusinessHoursStartLocal = Math.Clamp(input.AiBusinessHoursStartLocal, 0, 23);
        row.AiBusinessHoursEndLocal = Math.Clamp(input.AiBusinessHoursEndLocal, 0, 23);
        row.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    public async Task<CustomerServiceDailySummary> BuildDailySummaryAsync(
        int selectedNetworkId,
        CancellationToken ct = default)
    {
        List<int> scope = await PricingChargeHelper.GetCompanyScopeNetworkIdsForSelectedAsync(db, selectedNetworkId, ct);
        DateTime dayStartUtc = DateTime.UtcNow.Date;
        DateTime dayEndUtc = dayStartUtc.AddDays(1);

        int waiting = await db.CustomerServiceConversations.CountAsync(
            c => scope.Contains(c.NetworkId) && c.Status == CustomerServiceConversationStatus.WaitingHuman, ct);
        int open = await db.CustomerServiceConversations.CountAsync(
            c => scope.Contains(c.NetworkId) && c.Status == CustomerServiceConversationStatus.Open, ct);
        int proactiveToday = await db.CustomerServiceConversations.CountAsync(
            c => scope.Contains(c.NetworkId)
                 && c.IsProactive
                 && c.CreatedAtUtc >= dayStartUtc
                 && c.CreatedAtUtc < dayEndUtc, ct);
        int closedToday = await db.CustomerServiceConversations.CountAsync(
            c => scope.Contains(c.NetworkId)
                 && c.Status == CustomerServiceConversationStatus.Closed
                 && c.ClosedAtUtc != null
                 && c.ClosedAtUtc >= dayStartUtc
                 && c.ClosedAtUtc < dayEndUtc, ct);

        int pendingMaint = await (
            from m in db.MaintenanceRequests.AsNoTracking()
            join c in db.Clients.AsNoTracking() on m.ClientId equals c.Id
            where c.NetworkId.HasValue
                  && scope.Contains(c.NetworkId.Value)
                  && m.Status == MaintenanceRequestStatus.Pending
            select m.Id).CountAsync(ct);
        int pendingSpeed = await (
            from s in db.SpeedChangeRequests.AsNoTracking()
            join c in db.Clients.AsNoTracking() on s.ClientId equals c.Id
            where c.NetworkId.HasValue
                  && scope.Contains(c.NetworkId.Value)
                  && s.Status == SpeedChangeRequestStatus.Pending
            select s.Id).CountAsync(ct);

        string text =
            $"ملخص خدمة العملاء — اليوم\n" +
            $"• محادثات مفتوحة: {open}\n" +
            $"• بانتظار موظف: {waiting}\n" +
            $"• حملات استباقية اليوم: {proactiveToday}\n" +
            $"• أُغلقت اليوم: {closedToday}\n" +
            $"• صيانة معلّقة: {pendingMaint}\n" +
            $"• تغيير سرعة معلّق: {pendingSpeed}";

        return new CustomerServiceDailySummary
        {
            WaitingHuman = waiting,
            OpenConversations = open,
            ProactiveToday = proactiveToday,
            ClosedToday = closedToday,
            PendingMaintenance = pendingMaint,
            PendingSpeedChange = pendingSpeed,
            TextArabic = text
        };
    }

    public async Task RunBackgroundCycleAsync(CancellationToken ct = default)
    {
        List<NetworkCustomerServiceSettings> settingsList = await db.NetworkCustomerServiceSettings
            .Where(s => s.ProactiveOfflineEnabled || s.DailySummaryEnabled || s.AiEmployeeEnabled)
            .ToListAsync(ct);

        foreach (NetworkCustomerServiceSettings settings in settingsList)
        {
            try
            {
                if (settings.ProactiveOfflineEnabled)
                {
                    await RunOfflineOutreachForCompanyAsync(settings, ct);
                }

                if (settings.DailySummaryEnabled)
                {
                    await MaybeSendDailySummaryAsync(settings, ct);
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "CS ops cycle failed for network {NetworkId}", settings.NetworkId);
            }
        }

        try
        {
            await workforce.DetectAndNotifySlackForAllCompaniesAsync(ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "AI workforce slack cycle failed.");
        }

        try
        {
            const string forceMarker = "/tmp/radatik-force-curriculum";
            bool force = File.Exists(forceMarker);
            int trained = await curriculumTraining.RunTodayForAllCompaniesAsync(force, ct);
            if (force)
            {
                try { File.Delete(forceMarker); } catch { /* ignore */ }
                logger.LogInformation("AI curriculum force-run completed ({ThreadCount} desk drills).", trained);
            }
            else if (trained > 0)
            {
                logger.LogInformation("AI daily curriculum started {ThreadCount} desk drills.", trained);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "AI daily curriculum training failed.");
        }
    }

    public async Task<CustomerServiceActionResult> SendOutboundAsync(
        int selectedNetworkId,
        int conversationId,
        string actorUserId,
        CustomerServiceChannel channel,
        string? bodyOverride,
        CancellationToken ct = default)
    {
        List<int> scope = await PricingChargeHelper.GetCompanyScopeNetworkIdsForSelectedAsync(db, selectedNetworkId, ct);
        CustomerServiceConversation? conv = await db.CustomerServiceConversations
            .Include(c => c.Client)
            .FirstOrDefaultAsync(c => c.Id == conversationId && scope.Contains(c.NetworkId), ct);
        if (conv == null)
        {
            return Fail("المحادثة غير موجودة");
        }

        if (conv.Client == null)
        {
            return Fail("اربط مشتركاً قبل الإرسال الخارجي");
        }

        string body = string.IsNullOrWhiteSpace(bodyOverride)
            ? await db.CustomerServiceMessages.AsNoTracking()
                .Where(m => m.ConversationId == conv.Id
                            && (m.Author == CustomerServiceMessageAuthor.Employee
                                || m.Author == CustomerServiceMessageAuthor.Assistant))
                .OrderByDescending(m => m.CreatedAtUtc)
                .Select(m => m.Body)
                .FirstOrDefaultAsync(ct) ?? string.Empty
            : bodyOverride.Trim();

        if (string.IsNullOrWhiteSpace(body))
        {
            return Fail("لا توجد رسالة لإرسالها");
        }

        int companyId = await ResolveCompanyNetworkIdAsync(selectedNetworkId, ct);
        NetworkCustomerServiceSettings csSettings = await GetOrCreateSettingsAsync(selectedNetworkId, ct);
        if (channel == CustomerServiceChannel.Telegram && !csSettings.OutboundTelegramEnabled)
        {
            return Fail("إرسال تيليغرام غير مفعّل في إعدادات المساعد");
        }

        if (channel == CustomerServiceChannel.WhatsApp && !csSettings.OutboundWhatsAppEnabled)
        {
            return Fail("إرسال واتساب غير مفعّل في إعدادات المساعد");
        }

        NetworkClientRenewalReminderSettings? channels = await db.NetworkClientRenewalReminderSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.NetworkId == companyId, ct);
        if (channels == null)
        {
            return Fail("اضبط قنوات واتساب/تيليغرام من «تذكير تجديد المشتركين» أولاً");
        }

        (bool ok, string? error) result;
        if (channel == CustomerServiceChannel.Telegram)
        {
            string? chatId = conv.ExternalThreadId;
            if (string.IsNullOrWhiteSpace(chatId))
            {
                chatId = conv.Client.TelegramChatId;
            }

            if (string.IsNullOrWhiteSpace(channels.TelegramBotToken) || string.IsNullOrWhiteSpace(chatId))
            {
                return Fail("بوت تلغرام أو معرّف محادثة المشترك غير متوفر");
            }

            result = await outbound.SendTelegramAsync(channels.TelegramBotToken, chatId, body, ct);
            if (result.ok)
            {
                conv.Channel = CustomerServiceChannel.Telegram;
                conv.ExternalThreadId = chatId;
            }
        }
        else if (channel == CustomerServiceChannel.WhatsApp)
        {
            string phone = DigitsOnly(conv.ExternalThreadId);
            if (phone.Length == 0)
            {
                phone = DigitsOnly(conv.Client.PhoneNumber);
            }

            if (string.IsNullOrWhiteSpace(channels.WhatsAppApiUrl) || phone.Length == 0)
            {
                return Fail("واجهة واتساب أو رقم المشترك غير متوفر");
            }

            NetworkCustomerServiceSettings csForFrom = await GetOrCreateSettingsAsync(selectedNetworkId, ct);
            string? fromDigits = DigitsOnly(csForFrom.AiWhatsAppFromNumber);
            if (fromDigits.Length == 0)
            {
                fromDigits = DigitsOnly(channels.WhatsAppDisplayNumber);
            }

            result = await outbound.SendWhatsAppViaWebhookAsync(
                channels.WhatsAppApiUrl!,
                channels.WhatsAppApiAuthorizationHeader,
                phone,
                body,
                channels.WhatsAppApiBodyTemplate,
                fromNumberDigits: fromDigits.Length > 0 ? fromDigits : null,
                cancellationToken: ct);
            if (result.ok)
            {
                conv.Channel = CustomerServiceChannel.WhatsApp;
                conv.ExternalThreadId = phone;
            }
        }
        else
        {
            return Fail("اختر تيليغرام أو واتساب");
        }

        conv.UpdatedAtUtc = DateTime.UtcNow;
        await db.CustomerServiceMessages.AddAsync(new CustomerServiceMessage
        {
            ConversationId = conv.Id,
            Author = CustomerServiceMessageAuthor.System,
            AuthorUserId = actorUserId,
            Body = result.ok
                ? $"أُرسل عبر {ChannelLabel(channel)}."
                : $"فشل الإرسال عبر {ChannelLabel(channel)}: {result.error}",
            CreatedAtUtc = DateTime.UtcNow
        }, ct);
        await db.SaveChangesAsync(ct);

        return new CustomerServiceActionResult
        {
            Ok = result.ok,
            Message = result.ok ? $"تم الإرسال عبر {ChannelLabel(channel)}" : (result.error ?? "فشل الإرسال"),
            ConversationId = conv.Id
        };
    }

    public async Task<CustomerServiceActionResult> IngestTelegramUpdateAsync(
        string botTokenHint,
        long chatId,
        string text,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(text) || chatId == 0)
        {
            return Fail("رسالة فارغة");
        }

        string chatIdStr = chatId.ToString();
        string token = botTokenHint.Trim();

        // ابحث إعدادات التجديد التي تطابق البوت (كامل أو لاحقة المسار)
        List<NetworkClientRenewalReminderSettings> channelRows = await db.NetworkClientRenewalReminderSettings
            .AsNoTracking()
            .Where(s => s.TelegramBotToken != null && s.TelegramBotToken != "")
            .ToListAsync(ct);
        NetworkClientRenewalReminderSettings? channelSettings = channelRows.FirstOrDefault(s =>
            string.Equals(s.TelegramBotToken, token, StringComparison.Ordinal)
            || (token.Length >= 8
                && s.TelegramBotToken!.EndsWith(token, StringComparison.Ordinal)));

        if (channelSettings == null)
        {
            return Fail("بوت غير معروف");
        }

        List<int> scope = await PricingChargeHelper.GetCompanyScopeNetworkIdsAsync(db, channelSettings.NetworkId);
        Client? client = await db.Clients
            .FirstOrDefaultAsync(
                c => c.NetworkId.HasValue
                     && scope.Contains(c.NetworkId.Value)
                     && c.TelegramChatId == chatIdStr,
                ct);

        CustomerServiceConversation? conv = await db.CustomerServiceConversations
            .Where(c => scope.Contains(c.NetworkId)
                        && c.Status != CustomerServiceConversationStatus.Closed
                        && c.Channel == CustomerServiceChannel.Telegram
                        && c.ExternalThreadId == chatIdStr)
            .OrderByDescending(c => c.UpdatedAtUtc)
            .FirstOrDefaultAsync(ct);

        string? actorId = await ResolveActorUserIdAsync(channelSettings.NetworkId, ct);
        if (string.IsNullOrWhiteSpace(actorId))
        {
            return Fail("لا يوجد مستخدم نظام لإنشاء المحادثة");
        }

        bool aiEnabled = await aiEmployee.IsEnabledForNetworkAsync(channelSettings.NetworkId, ct);
        CustomerServiceConversationStatus initialStatus = aiEnabled
            ? CustomerServiceConversationStatus.Open
            : CustomerServiceConversationStatus.WaitingHuman;

        if (conv == null)
        {
            conv = new CustomerServiceConversation
            {
                NetworkId = client?.NetworkId ?? channelSettings.NetworkId,
                ClientId = client?.Id,
                CreatedByUserId = actorId,
                Status = initialStatus,
                Subject = aiEnabled ? "محادثة مع موظف AI" : "رسالة تيليغرام واردة",
                ContactPhone = client?.PhoneNumber,
                Channel = CustomerServiceChannel.Telegram,
                ExternalThreadId = chatIdStr,
                CreatedAtUtc = DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow
            };
            db.CustomerServiceConversations.Add(conv);
            await db.SaveChangesAsync(ct);
        }
        else
        {
            // لا تُلغِ وضع انتظار الموظف إن حوّل يدوياً؛ وإلا أعد للمساعد/AI
            if (conv.Status != CustomerServiceConversationStatus.WaitingHuman)
            {
                conv.Status = initialStatus;
            }

            conv.UpdatedAtUtc = DateTime.UtcNow;
            if (client != null && !conv.ClientId.HasValue)
            {
                conv.ClientId = client.Id;
            }
        }

        string customerText = Truncate(text.Trim(), 4000);
        db.CustomerServiceMessages.Add(new CustomerServiceMessage
        {
            ConversationId = conv.Id,
            Author = CustomerServiceMessageAuthor.Customer,
            Body = customerText,
            CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync(ct);

        if (aiEnabled && conv.Status != CustomerServiceConversationStatus.WaitingHuman)
        {
            try
            {
                await aiEmployee.HandleCustomerTurnAsync(
                    conv.NetworkId,
                    conv.Id,
                    customerText,
                    actorId,
                    sendToExternalChannel: true,
                    ct);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "AI auto-reply failed for telegram conversation {Id}", conv.Id);
            }
        }

        return new CustomerServiceActionResult
        {
            Ok = true,
            Message = aiEnabled ? "تم استلام الرسالة ورد موظف AI" : "تم استلام الرسالة",
            ConversationId = conv.Id
        };
    }

    private async Task RunOfflineOutreachForCompanyAsync(
        NetworkCustomerServiceSettings settings,
        CancellationToken ct)
    {
        DateTime damascusNow = AppClock.Now;
        if (!OfflineOutreachThreshold.IsWithinOutreachWindow(
                damascusNow, settings.OfflineOutreachStartLocal, settings.OfflineOutreachEndLocal))
        {
            return;
        }

        List<int> scope = await PricingChargeHelper.GetCompanyScopeNetworkIdsAsync(db, settings.NetworkId);
        DateTime dayUtc = DateTime.UtcNow.Date;
        int thresholdValue = settings.OfflineThresholdValue > 0
            ? settings.OfflineThresholdValue
            : Math.Max(1, settings.OfflineThresholdDays);
        OfflineThresholdUnit thresholdUnit = settings.OfflineThresholdValue > 0
            ? settings.OfflineThresholdUnit
            : OfflineThresholdUnit.Day;
        DateTime cutoff = OfflineOutreachThreshold.CutoffUtc(thresholdValue, thresholdUnit);
        string? actorId = await ResolveActorUserIdAsync(settings.NetworkId, ct);
        if (string.IsNullOrWhiteSpace(actorId))
        {
            logger.LogWarning("CS proactive skipped — no actor for network {NetworkId}", settings.NetworkId);
            return;
        }

        // أ) انقطاع اتصال PPP لمشترك فعّال
        // ب) فصل/انتهاء اشتراك تجاوز العتبة (ServiceEndDate أو LastSeen)
        List<Client> candidates = await db.Clients
            .AsNoTracking()
            .Where(c => c.NetworkId.HasValue
                        && scope.Contains(c.NetworkId.Value)
                        && !string.IsNullOrWhiteSpace(c.PhoneNumber)
                        && (
                            (c.IsActive
                             && c.LastSeenOnlineUtc != null
                             && c.LastSeenOnlineUtc <= cutoff)
                            ||
                            (!c.IsActive
                             && (
                                 (c.ServiceEndDate != null && c.ServiceEndDate <= cutoff)
                                 || (c.LastSeenOnlineUtc != null && c.LastSeenOnlineUtc <= cutoff)
                             ))
                            ||
                            (c.IsActive
                             && c.ServiceEndDate != null
                             && c.ServiceEndDate <= cutoff)
                        ))
            .OrderBy(c => c.LastSeenOnlineUtc ?? c.ServiceEndDate ?? c.CreatedDate)
            .Take(40)
            .ToListAsync(ct);

        NetworkClientRenewalReminderSettings? channels = null;
        if (settings.NotifyClientOnOffline)
        {
            channels = await db.NetworkClientRenewalReminderSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.NetworkId == settings.NetworkId, ct);
        }

        var faultsAgent = await db.NetworkCustomerServiceAiAgents.AsNoTracking()
            .Where(a => a.NetworkId == settings.NetworkId
                        && a.IsEnabled
                        && a.Role == CustomerServiceAiAgentRole.Faults)
            .OrderBy(a => a.SortOrder)
            .Select(a => new { a.Id, a.DisplayName })
            .FirstOrDefaultAsync(ct);
        int? faultsAgentId = faultsAgent?.Id;
        string faultsAgentName = !string.IsNullOrWhiteSpace(faultsAgent?.DisplayName)
            ? faultsAgent.DisplayName
            : (string.IsNullOrWhiteSpace(settings.AiDisplayName) ? "خدمة العملاء" : settings.AiDisplayName);

        foreach (Client client in candidates)
        {
            bool already = await db.CustomerServiceOutreachLogs.AnyAsync(
                l => l.CompanyNetworkId == settings.NetworkId
                     && l.ClientId == client.Id
                     && l.Kind == CustomerServiceOutreachKind.OfflineProactive
                     && l.DayUtc == dayUtc, ct);
            if (already)
            {
                continue;
            }

            bool openProactive = await db.CustomerServiceConversations.AnyAsync(
                c => c.ClientId == client.Id
                     && c.IsProactive
                     && c.Status != CustomerServiceConversationStatus.Closed, ct);
            if (openProactive)
            {
                db.CustomerServiceOutreachLogs.Add(new CustomerServiceOutreachLog
                {
                    CompanyNetworkId = settings.NetworkId,
                    ClientId = client.Id,
                    Kind = CustomerServiceOutreachKind.OfflineProactive,
                    DayUtc = dayUtc,
                    Success = true,
                    Note = "محادثة استباقية مفتوحة مسبقاً"
                });
                await db.SaveChangesAsync(ct);
                continue;
            }

            int? conversationId = null;
            string reasonKind = ResolveOfflineReasonKind(client, cutoff);
            string offlineLabel = BuildOfflineOutreachLabel(client, reasonKind);

            if (settings.CreateConversationOnOffline)
            {
                var conv = new CustomerServiceConversation
                {
                    NetworkId = client.NetworkId!.Value,
                    ClientId = client.Id,
                    CreatedByUserId = actorId,
                    Status = CustomerServiceConversationStatus.Open,
                    Subject = reasonKind == "cut"
                        ? "تواصل استباقي — فصل/انتهاء اشتراك"
                        : "تواصل استباقي — انقطاع اتصال",
                    ContactPhone = client.PhoneNumber,
                    IsProactive = true,
                    Channel = CustomerServiceChannel.Internal,
                    ActiveAiAgentId = faultsAgentId,
                    IntentCategory = CustomerServiceIntentCategory.Outage,
                    CreatedAtUtc = DateTime.UtcNow,
                    UpdatedAtUtc = DateTime.UtcNow
                };
                db.CustomerServiceConversations.Add(conv);
                await db.SaveChangesAsync(ct);
                conversationId = conv.Id;

                string clientMessage = BuildFaultsWhatsAppOutreachMessage(
                    client, faultsAgentName, offlineLabel, reasonKind);
                db.CustomerServiceMessages.Add(new CustomerServiceMessage
                {
                    ConversationId = conv.Id,
                    Author = CustomerServiceMessageAuthor.Assistant,
                    AiAgentId = faultsAgentId,
                    Body = clientMessage,
                    SuggestedAction = "handoff",
                    CreatedAtUtc = DateTime.UtcNow
                });
                await db.SaveChangesAsync(ct);
            }

            if (settings.NotifyStaffOnOffline)
            {
                await NotifyStaffOfflineAsync(settings.NetworkId, client, offlineLabel, conversationId, ct);
            }

            if (settings.NotifyClientOnOffline
                && channels != null
                && conversationId.HasValue
                && settings.OutboundWhatsAppEnabled)
            {
                string msg = BuildFaultsWhatsAppOutreachMessage(
                    client, faultsAgentName, offlineLabel, reasonKind);
                await TryNotifyClientChannelsAsync(
                    channels, settings, client, msg, conversationId.Value, ct);
            }

            db.CustomerServiceOutreachLogs.Add(new CustomerServiceOutreachLog
            {
                CompanyNetworkId = settings.NetworkId,
                ClientId = client.Id,
                ConversationId = conversationId,
                Kind = CustomerServiceOutreachKind.OfflineProactive,
                DayUtc = dayUtc,
                Success = true,
                Note = Truncate($"{reasonKind}:{offlineLabel}", 200)
            });
            await db.SaveChangesAsync(ct);
        }
    }

    private static string ResolveOfflineReasonKind(Client client, DateTime cutoffUtc)
    {
        bool cut = !client.IsActive
                   || (client.ServiceEndDate.HasValue && client.ServiceEndDate.Value <= cutoffUtc);
        return cut ? "cut" : "offline";
    }

    private static string BuildOfflineOutreachLabel(Client client, string reasonKind)
    {
        if (reasonKind == "cut")
        {
            if (client.ServiceEndDate.HasValue)
            {
                return $"منذ انتهاء/فصل الخدمة في {client.ServiceEndDate.Value:yyyy/MM/dd}";
            }

            if (client.LastSeenOnlineUtc.HasValue)
            {
                string age = ClientOfflineDuration.FormatArabicLabel(
                    isActive: true, isCurrentlyConnected: false, client.LastSeenOnlineUtc);
                return string.IsNullOrWhiteSpace(age) ? "خدمة مفصولة" : $"خدمة مفصولة ({age})";
            }

            return "خدمة مفصولة أو منتهية";
        }

        string label = ClientOfflineDuration.FormatArabicLabel(
            client.IsActive, isCurrentlyConnected: false, client.LastSeenOnlineUtc);
        return string.IsNullOrWhiteSpace(label) ? "غير متصل" : label;
    }

    private static string BuildFaultsWhatsAppOutreachMessage(
        Client client,
        string agentName,
        string offlineLabel,
        string reasonKind)
    {
        string statusPhrase = reasonKind == "cut"
            ? $"نلاحظ أن اشتراكك ({client.UserName}) مفصول أو منتهٍ {offlineLabel}"
            : $"نلاحظ أن اشتراكك ({client.UserName}) غير متصل {offlineLabel}";

        return
            $"مرحباً {client.Name}، معك {agentName} من خدمة العملاء.\n" +
            $"{statusPhrase}.\n" +
            "نود السؤال عن سبب فصل/انقطاع الاتصال، وكيف يمكننا مساعدتك؟\n" +
            "وهل تحتاج مساعدة فني بشري إذا كانت لديك مشكلة تقنية؟\n" +
            "يسعدنا ردك هنا على واتساب وسنكمل معك.";
    }

    public async Task SaveDailySummaryScheduleAsync(
        int selectedNetworkId,
        bool enabled,
        int hourLocal,
        int minuteLocal,
        CancellationToken ct = default)
    {
        NetworkCustomerServiceSettings row = await GetOrCreateSettingsAsync(selectedNetworkId, ct);
        row.DailySummaryEnabled = enabled;
        row.DailySummaryHourLocal = Math.Clamp(hourLocal, 0, 23);
        row.DailySummaryMinuteLocal = Math.Clamp(minuteLocal, 0, 59);
        row.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>هل حان وقت إرسال الملخص حسب توقيت دمشق ليوم تقويمي واحد؟</summary>
    public static bool IsDailySummaryDue(
        DateTime damascusNow,
        int hourLocal,
        int minuteLocal,
        DateTime? lastSentLocalDate)
    {
        DateTime localDay = damascusNow.Date;
        if (lastSentLocalDate == localDay)
        {
            return false;
        }

        int targetMinutes = (Math.Clamp(hourLocal, 0, 23) * 60) + Math.Clamp(minuteLocal, 0, 59);
        int nowMinutes = (damascusNow.Hour * 60) + damascusNow.Minute;
        return nowMinutes >= targetMinutes;
    }

    private async Task MaybeSendDailySummaryAsync(
        NetworkCustomerServiceSettings settings,
        CancellationToken ct)
    {
        DateTime damascusNow = SubscriptionCutoff.Now();
        if (!IsDailySummaryDue(
                damascusNow,
                settings.DailySummaryHourLocal,
                settings.DailySummaryMinuteLocal,
                settings.LastDailySummaryUtcDate))
        {
            return;
        }

        DateTime localDay = damascusNow.Date;
        CustomerServiceDailySummary summary = await BuildDailySummaryAsync(settings.NetworkId, ct);
        List<string> recipients = await GetStaffRecipientIdsAsync(settings.NetworkId, ct);
        DateTime createdAt = DateTime.UtcNow;
        foreach (string userId in recipients)
        {
            string key = $"CsDailySummary:{settings.NetworkId}:{userId}:{localDay:yyyyMMdd}";
            bool exists = await db.UserNotifications.AnyAsync(n => n.Key == key, ct);
            if (exists)
            {
                continue;
            }

            db.UserNotifications.Add(new UserNotification
            {
                Key = key,
                UserId = userId,
                NetworkId = settings.NetworkId,
                Type = NotificationType.CustomerServiceDailySummary,
                Title = "ملخص خدمة العملاء اليومي",
                Message = Truncate(summary.TextArabic, 1000),
                CreatedAt = createdAt,
                IsRead = false
            });
        }

        // يُخزَّن تاريخ يوم دمشق (عمود date) لمنع التكرار في نفس اليوم المحلي.
        settings.LastDailySummaryUtcDate = localDay;
        settings.UpdatedAtUtc = DateTime.UtcNow;
        db.CustomerServiceOutreachLogs.Add(new CustomerServiceOutreachLog
        {
            CompanyNetworkId = settings.NetworkId,
            Kind = CustomerServiceOutreachKind.DailySummary,
            DayUtc = localDay,
            Success = true,
            Note = $"waiting={summary.WaitingHuman};open={summary.OpenConversations};at={settings.DailySummaryHourLocal:00}:{settings.DailySummaryMinuteLocal:00}"
        });
        await db.SaveChangesAsync(ct);
    }

    private async Task NotifyStaffOfflineAsync(
        int companyNetworkId,
        Client client,
        string offlineLabel,
        int? conversationId,
        CancellationToken ct)
    {
        List<string> recipients = await GetStaffRecipientIdsAsync(companyNetworkId, ct);
        DateTime now = DateTime.Now;
        DateTime day = DateTime.UtcNow.Date;
        foreach (string userId in recipients)
        {
            string key = $"CsOffline:{client.Id}:{userId}:{day:yyyyMMdd}";
            if (await db.UserNotifications.AnyAsync(n => n.Key == key, ct))
            {
                continue;
            }

            string msg = conversationId.HasValue
                ? $"المشترك {client.Name} ({client.UserName}) منقطع {offlineLabel}. محادثة #{conversationId}."
                : $"المشترك {client.Name} ({client.UserName}) منقطع {offlineLabel}.";

            db.UserNotifications.Add(new UserNotification
            {
                Key = key,
                UserId = userId,
                NetworkId = client.NetworkId ?? companyNetworkId,
                Type = NotificationType.CustomerServiceOfflineOutreach,
                Title = "توعية استباقية — انقطاع مشترك",
                Message = Truncate(msg, 1000),
                CreatedAt = now,
                IsRead = false
            });
        }

        await db.SaveChangesAsync(ct);
    }

    private async Task TryNotifyClientChannelsAsync(
        NetworkClientRenewalReminderSettings channels,
        NetworkCustomerServiceSettings csSettings,
        Client client,
        string message,
        int conversationId,
        CancellationToken ct)
    {
        CustomerServiceConversation? conv = await db.CustomerServiceConversations
            .FirstOrDefaultAsync(c => c.Id == conversationId, ct);
        if (conv == null)
        {
            return;
        }

        if (channels.SendTelegram
            && channels.TelegramVerifiedAt.HasValue
            && !string.IsNullOrWhiteSpace(channels.TelegramBotToken)
            && !string.IsNullOrWhiteSpace(client.TelegramChatId))
        {
            (bool ok, string? error) r = await outbound.SendTelegramAsync(
                channels.TelegramBotToken!, client.TelegramChatId!, message, ct);
            if (r.ok)
            {
                conv.Channel = CustomerServiceChannel.Telegram;
                conv.ExternalThreadId = client.TelegramChatId;
            }

            db.CustomerServiceMessages.Add(new CustomerServiceMessage
            {
                ConversationId = conversationId,
                Author = CustomerServiceMessageAuthor.System,
                Body = r.ok ? "أُرسل تنبيه استباقي عبر تيليغرام للعميل." : $"فشل تيليغرام: {r.error}",
                CreatedAtUtc = DateTime.UtcNow
            });
        }

        bool whatsAppReady = (channels.SendWhatsApp || csSettings.OutboundWhatsAppEnabled)
                             && channels.WhatsAppVerifiedAt.HasValue
                             && !string.IsNullOrWhiteSpace(channels.WhatsAppApiUrl);
        if (whatsAppReady)
        {
            string phone = DigitsOnly(client.PhoneNumber);
            if (phone.Length > 0)
            {
                string fromDigits = DigitsOnly(csSettings.AiWhatsAppFromNumber);
                if (fromDigits.Length == 0)
                {
                    fromDigits = DigitsOnly(channels.WhatsAppDisplayNumber);
                }

                (bool ok, string? error) r = await outbound.SendWhatsAppViaWebhookAsync(
                    channels.WhatsAppApiUrl!,
                    channels.WhatsAppApiAuthorizationHeader,
                    phone,
                    message,
                    channels.WhatsAppApiBodyTemplate,
                    fromNumberDigits: fromDigits.Length > 0 ? fromDigits : null,
                    cancellationToken: ct);
                if (r.ok)
                {
                    conv.Channel = CustomerServiceChannel.WhatsApp;
                    conv.ExternalThreadId = phone;
                }

                db.CustomerServiceMessages.Add(new CustomerServiceMessage
                {
                    ConversationId = conversationId,
                    Author = CustomerServiceMessageAuthor.System,
                    Body = r.ok
                        ? "أُرسل تنبيه استباقي عبر واتساب للعميل (موظف الأعطال AI)."
                        : $"فشل واتساب: {r.error}",
                    CreatedAtUtc = DateTime.UtcNow
                });
            }
        }

        conv.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    private async Task<List<string>> GetStaffRecipientIdsAsync(int companyNetworkId, CancellationToken ct)
    {
        HashSet<string> ids = new(StringComparer.OrdinalIgnoreCase);
        List<int> scope = await PricingChargeHelper.GetCompanyScopeNetworkIdsAsync(db, companyNetworkId);

        string? managerId = await db.Networks.AsNoTracking()
            .Where(n => n.Id == companyNetworkId)
            .Select(n => n.ManagerUserId)
            .FirstOrDefaultAsync(ct);
        if (!string.IsNullOrWhiteSpace(managerId))
        {
            ids.Add(managerId);
        }

        List<string> csStaff = await db.Users.AsNoTracking()
            .Where(u => u.NetworkId.HasValue
                        && scope.Contains(u.NetworkId.Value)
                        && u.EmployeeDepartment == EmployeeDepartment.CustomerService)
            .Select(u => u.Id)
            .ToListAsync(ct);
        foreach (string id in csStaff)
        {
            ids.Add(id);
        }

        string? roleId = await db.Roles.AsNoTracking()
            .Where(r => r.Name == RoleNames.NetworkAdministrator)
            .Select(r => r.Id)
            .FirstOrDefaultAsync(ct);
        if (!string.IsNullOrWhiteSpace(roleId))
        {
            List<string> admins = await db.Users.AsNoTracking()
                .Where(u => u.NetworkId.HasValue && scope.Contains(u.NetworkId.Value))
                .Join(db.UserRoles.AsNoTracking().Where(ur => ur.RoleId == roleId),
                    u => u.Id, ur => ur.UserId, (u, _) => u.Id)
                .Distinct()
                .ToListAsync(ct);
            foreach (string id in admins)
            {
                ids.Add(id);
            }
        }

        return ids.ToList();
    }

    private async Task<string?> ResolveActorUserIdAsync(int companyNetworkId, CancellationToken ct)
    {
        string? managerId = await db.Networks.AsNoTracking()
            .Where(n => n.Id == companyNetworkId)
            .Select(n => n.ManagerUserId)
            .FirstOrDefaultAsync(ct);
        if (!string.IsNullOrWhiteSpace(managerId))
        {
            return managerId;
        }

        List<int> scope = await PricingChargeHelper.GetCompanyScopeNetworkIdsAsync(db, companyNetworkId);
        return await db.Users.AsNoTracking()
            .Where(u => u.NetworkId.HasValue && scope.Contains(u.NetworkId.Value))
            .OrderBy(u => u.Id)
            .Select(u => u.Id)
            .FirstOrDefaultAsync(ct);
    }

    private async Task<int> ResolveCompanyNetworkIdAsync(int selectedNetworkId, CancellationToken ct)
    {
        var selected = await db.Networks.AsNoTracking()
            .Where(n => n.Id == selectedNetworkId)
            .Select(n => new { n.Id, n.ParentNetworkId })
            .FirstOrDefaultAsync(ct);
        if (selected == null)
        {
            return selectedNetworkId;
        }

        return selected.ParentNetworkId ?? selected.Id;
    }

    private static CustomerServiceActionResult Fail(string message) =>
        new() { Ok = false, Message = message };

    private static string ChannelLabel(CustomerServiceChannel channel) => channel switch
    {
        CustomerServiceChannel.Telegram => "تيليغرام",
        CustomerServiceChannel.WhatsApp => "واتساب",
        _ => "داخلي"
    };

    private static string DigitsOnly(string? s)
    {
        if (string.IsNullOrWhiteSpace(s))
        {
            return string.Empty;
        }

        StringBuilder sb = new(s.Length);
        foreach (char c in s)
        {
            if (char.IsDigit(c))
            {
                sb.Append(c);
            }
        }

        return sb.ToString();
    }

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max];
}
