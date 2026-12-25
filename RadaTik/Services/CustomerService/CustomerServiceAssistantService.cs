using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Services.Auth;
using RadaTik.Services.Clients;

namespace RadaTik.Services.CustomerService;

public sealed class CustomerServiceAssistantService(
    ApplicationDbContext db,
    IClientListQueryService clientListQuery,
    IRequestNotificationService requestNotifications,
    ICustomerServiceAiEmployeeService aiEmployee,
    ICustomerServiceTransparencyService transparency,
    ISubscriberFaultDiagnosisService faultDiagnosis,
    ILogger<CustomerServiceAssistantService> logger)
    : ICustomerServiceAssistantService
{
    public async Task<IReadOnlyList<CustomerServiceInboxItem>> ListInboxAsync(
        int networkId,
        string? statusFilter,
        CancellationToken ct = default)
    {
        List<int> scope = await PricingChargeHelper.GetCompanyScopeNetworkIdsForSelectedAsync(db, networkId, ct);
        IQueryable<CustomerServiceConversation> q = db.CustomerServiceConversations
            .AsNoTracking()
            .Where(c => scope.Contains(c.NetworkId) && !c.IsManagerDesk);

        if (string.Equals(statusFilter, "open", StringComparison.OrdinalIgnoreCase))
        {
            q = q.Where(c => c.Status == CustomerServiceConversationStatus.Open);
        }
        else if (string.Equals(statusFilter, "waiting", StringComparison.OrdinalIgnoreCase))
        {
            q = q.Where(c => c.Status == CustomerServiceConversationStatus.WaitingHuman);
        }
        else if (string.Equals(statusFilter, "closed", StringComparison.OrdinalIgnoreCase))
        {
            q = q.Where(c => c.Status == CustomerServiceConversationStatus.Closed);
        }
        else
        {
            q = q.Where(c => c.Status != CustomerServiceConversationStatus.Closed);
        }

        List<CustomerServiceConversation> rows = await q
            .Include(c => c.Client)
            .Include(c => c.ActiveAiAgent)
            .OrderByDescending(c => c.UpdatedAtUtc)
            .Take(100)
            .ToListAsync(ct);

        List<int> ids = rows.Select(r => r.Id).ToList();
        Dictionary<int, string> lastBodies = [];
        if (ids.Count > 0)
        {
            List<CustomerServiceMessage> recent = await db.CustomerServiceMessages
                .AsNoTracking()
                .Where(m => ids.Contains(m.ConversationId))
                .OrderByDescending(m => m.CreatedAtUtc)
                .ToListAsync(ct);
            foreach (CustomerServiceMessage msg in recent)
            {
                lastBodies.TryAdd(msg.ConversationId, msg.Body);
            }
        }

        return rows.Select(r => new CustomerServiceInboxItem
        {
            Id = r.Id,
            Status = r.Status,
            Subject = r.Subject,
            ContactPhone = r.ContactPhone,
            ClientId = r.ClientId,
            ClientName = r.Client?.Name,
            ClientUserName = r.Client?.UserName,
            UpdatedAtUtc = r.UpdatedAtUtc,
            LastMessagePreview = Truncate(lastBodies.GetValueOrDefault(r.Id), 120),
            LinkedMaintenanceRequestId = r.LinkedMaintenanceRequestId,
            LinkedSpeedChangeRequestId = r.LinkedSpeedChangeRequestId,
            Channel = r.Channel,
            IsProactive = r.IsProactive,
            ActiveAiAgentName = r.ActiveAiAgent?.DisplayName,
            IntentCategory = r.IntentCategory
        }).ToList();
    }

    public async Task<int> CountWaitingHumanAsync(int networkId, CancellationToken ct = default)
    {
        List<int> scope = await PricingChargeHelper.GetCompanyScopeNetworkIdsForSelectedAsync(db, networkId, ct);
        return await db.CustomerServiceConversations
            .AsNoTracking()
            .CountAsync(
                c => scope.Contains(c.NetworkId)
                     && !c.IsManagerDesk
                     && c.Status == CustomerServiceConversationStatus.WaitingHuman,
                ct);
    }

    public async Task<CustomerServiceConversationDetail?> GetConversationAsync(
        int networkId,
        int conversationId,
        CancellationToken ct = default)
    {
        CustomerServiceConversation? conv = await LoadScopedConversationAsync(networkId, conversationId, tracking: false, ct);
        if (conv == null)
        {
            return null;
        }

        return await ToDetailAsync(conv, ct);
    }

    public async Task<CustomerServiceActionResult> StartConversationAsync(
        int networkId,
        string createdByUserId,
        string? subject,
        string? contactPhoneOrUserName,
        string? openingNote,
        CancellationToken ct = default)
    {
        List<int> scope = await PricingChargeHelper.GetCompanyScopeNetworkIdsForSelectedAsync(db, networkId, ct);
        ClientLookupResult lookup = await LookupClientsAsync(scope, contactPhoneOrUserName, ct);

        var conv = new CustomerServiceConversation
        {
            NetworkId = networkId,
            CreatedByUserId = createdByUserId,
            AssignedToUserId = createdByUserId,
            Status = CustomerServiceConversationStatus.Open,
            Subject = string.IsNullOrWhiteSpace(subject) ? "استفسار خدمة عملاء" : subject.Trim(),
            ContactPhone = string.IsNullOrWhiteSpace(contactPhoneOrUserName) ? null : contactPhoneOrUserName.Trim(),
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        };

        if (lookup.Exact != null)
        {
            conv.ClientId = lookup.Exact.Id;
            if (string.IsNullOrWhiteSpace(conv.ContactPhone))
            {
                conv.ContactPhone = lookup.Exact.PhoneNumber;
            }
        }

        db.CustomerServiceConversations.Add(conv);
        await db.SaveChangesAsync(ct);

        string welcome = BuildWelcomeMessage(lookup);
        await AddMessageAsync(conv.Id, CustomerServiceMessageAuthor.Assistant, null, welcome, suggestedAction: null, ct);

        if (!string.IsNullOrWhiteSpace(openingNote))
        {
            await AddMessageAsync(
                conv.Id,
                CustomerServiceMessageAuthor.Employee,
                createdByUserId,
                openingNote.Trim(),
                suggestedAction: null,
                ct);
            AssistantReply openingReply = await BuildAssistantReplyAsync(conv, openingNote.Trim(), ct);
            await AddMessageAsync(
                conv.Id,
                CustomerServiceMessageAuthor.Assistant,
                null,
                openingReply.Body,
                openingReply.SuggestedAction,
                ct);
        }

        if (lookup.Ambiguous.Count > 1)
        {
            await AddMessageAsync(
                conv.Id,
                CustomerServiceMessageAuthor.System,
                null,
                "وُجد أكثر من مشترك مطابق. اختر المشترك من القائمة الجانبية لربط المحادثة.",
                suggestedAction: null,
                ct);
        }

        CustomerServiceConversationDetail? detail = await GetConversationAsync(networkId, conv.Id, ct);
        if (detail != null && lookup.Ambiguous.Count > 1)
        {
            detail = new CustomerServiceConversationDetail
            {
                Id = detail.Id,
                Status = detail.Status,
                Subject = detail.Subject,
                ContactPhone = detail.ContactPhone,
                NetworkId = detail.NetworkId,
                ClientId = detail.ClientId,
                ClientName = detail.ClientName,
                ClientUserName = detail.ClientUserName,
                ClientPhone = detail.ClientPhone,
                ClientIsActive = detail.ClientIsActive,
                AccountExpirationDate = detail.AccountExpirationDate,
                LastSeenOnlineUtc = detail.LastSeenOnlineUtc,
                IsConnected = detail.IsConnected,
                LiveReady = detail.LiveReady,
                OfflineLabel = detail.OfflineLabel,
                LinkedMaintenanceRequestId = detail.LinkedMaintenanceRequestId,
                Messages = detail.Messages,
                AmbiguousMatches = lookup.Ambiguous
            };
        }

        return new CustomerServiceActionResult
        {
            Ok = true,
            Message = "تم فتح المحادثة",
            ConversationId = conv.Id,
            Detail = detail
        };
    }

    public async Task<CustomerServiceActionResult> LinkClientAsync(
        int networkId,
        int conversationId,
        int clientId,
        string actorUserId,
        CancellationToken ct = default)
    {
        CustomerServiceConversation? conv = await LoadScopedConversationAsync(networkId, conversationId, tracking: true, ct);
        if (conv == null)
        {
            return Fail("المحادثة غير موجودة");
        }

        List<int> scope = await PricingChargeHelper.GetCompanyScopeNetworkIdsForSelectedAsync(db, networkId, ct);
        Client? client = await db.Clients
            .AsNoTracking()
            .FirstOrDefaultAsync(
                c => c.Id == clientId && c.NetworkId.HasValue && scope.Contains(c.NetworkId.Value),
                ct);
        if (client == null)
        {
            return Fail("المشترك غير موجود ضمن نطاق شبكتك");
        }

        conv.ClientId = client.Id;
        conv.ContactPhone ??= client.PhoneNumber;
        conv.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        await AddMessageAsync(
            conv.Id,
            CustomerServiceMessageAuthor.System,
            actorUserId,
            $"تم ربط المحادثة بالمشترك: {client.Name} ({client.UserName})",
            suggestedAction: null,
            ct);

        string status = await BuildClientStatusCardAsync(client, networkId, ct);
        await AddMessageAsync(conv.Id, CustomerServiceMessageAuthor.Assistant, null, status, "create_ticket", ct);

        return new CustomerServiceActionResult
        {
            Ok = true,
            Message = "تم الربط",
            ConversationId = conv.Id,
            Detail = await GetConversationAsync(networkId, conversationId, ct)
        };
    }

    public async Task<CustomerServiceActionResult> PostEmployeeMessageAsync(
        int networkId,
        int conversationId,
        string employeeUserId,
        string body,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return Fail("اكتب رسالة أولاً");
        }

        CustomerServiceConversation? conv = await LoadScopedConversationAsync(networkId, conversationId, tracking: true, ct);
        if (conv == null)
        {
            return Fail("المحادثة غير موجودة");
        }

        if (conv.Status == CustomerServiceConversationStatus.Closed)
        {
            return Fail("المحادثة مغلقة");
        }

        string text = body.Trim();
        await AddMessageAsync(conv.Id, CustomerServiceMessageAuthor.Employee, employeeUserId, text, null, ct);

        if (conv.Status == CustomerServiceConversationStatus.WaitingHuman)
        {
            conv.UpdatedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            return new CustomerServiceActionResult
            {
                Ok = true,
                Message = "تم الإرسال (بانتظار الموظف — المساعد متوقف)",
                ConversationId = conv.Id,
                Detail = await GetConversationAsync(networkId, conversationId, ct)
            };
        }

        // موظف AI إن وُجد مفتاح وإعدادات؛ وإلا المساعد بالقواعد
        if (await aiEmployee.IsEnabledForNetworkAsync(networkId, ct))
        {
            CustomerServiceActionResult ai = await aiEmployee.HandleCustomerTurnAsync(
                networkId,
                conversationId,
                text,
                employeeUserId,
                sendToExternalChannel: conv.Channel != CustomerServiceChannel.Internal,
                ct);
            if (ai.Ok)
            {
                return ai;
            }

            logger.LogInformation("AI employee skipped/fallback: {Message}", ai.Message);
        }

        AssistantReply reply = await BuildAssistantReplyAsync(conv, text, ct);
        await AddMessageAsync(conv.Id, CustomerServiceMessageAuthor.Assistant, null, reply.Body, reply.SuggestedAction, ct);
        conv.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        return new CustomerServiceActionResult
        {
            Ok = true,
            Message = "تم الرد",
            ConversationId = conv.Id,
            Detail = await GetConversationAsync(networkId, conversationId, ct)
        };
    }

    public async Task<CustomerServiceActionResult> CreateMaintenanceTicketAsync(
        int networkId,
        int conversationId,
        string actorUserId,
        string? extraNote,
        CancellationToken ct = default)
    {
        CustomerServiceConversation? conv = await LoadScopedConversationAsync(networkId, conversationId, tracking: true, ct);
        if (conv == null)
        {
            return Fail("المحادثة غير موجودة");
        }

        if (!conv.ClientId.HasValue)
        {
            return Fail("اربط مشتركاً بالمحادثة قبل فتح طلب صيانة");
        }

        if (conv.LinkedMaintenanceRequestId.HasValue)
        {
            return Fail($"طلب صيانة مرتبط مسبقاً #{conv.LinkedMaintenanceRequestId}");
        }

        Client? client = await db.Clients
            .Include(c => c.Receiver)
            .FirstOrDefaultAsync(c => c.Id == conv.ClientId.Value, ct);
        if (client == null)
        {
            return Fail("المشترك غير موجود");
        }

        string desc = "طلب صيانة من مساعد خدمة العملاء.";
        if (!string.IsNullOrWhiteSpace(extraNote))
        {
            desc += " " + extraNote.Trim();
        }

        string? lastEmployee = await db.CustomerServiceMessages
            .AsNoTracking()
            .Where(m => m.ConversationId == conv.Id && m.Author == CustomerServiceMessageAuthor.Employee)
            .OrderByDescending(m => m.CreatedAtUtc)
            .Select(m => m.Body)
            .FirstOrDefaultAsync(ct);
        if (!string.IsNullOrWhiteSpace(lastEmployee))
        {
            desc += " ملاحظة الموظف: " + Truncate(lastEmployee, 400);
        }

        if (desc.Length > 1000)
        {
            desc = desc[..1000];
        }

        ClientLiveSessionInfo live = await clientListQuery.GetClientLiveSessionAsync(networkId, client, forceRefresh: false, ct);
        MaintenanceType type = live.Ready && !live.IsConnected
            ? MaintenanceType.NoInternet
            : MaintenanceType.Other;
        RequestPriority priority = ClientOfflineDuration.IsOfflineAtLeast(
            client.IsActive, live.IsConnected, client.LastSeenOnlineUtc, 2)
            ? RequestPriority.High
            : RequestPriority.Normal;

        var request = new MaintenanceRequest
        {
            ClientId = client.Id,
            Type = type,
            Description = desc,
            Priority = priority,
            Status = MaintenanceRequestStatus.Pending,
            RequestDate = DateTime.Now,
            ContactPhone = conv.ContactPhone ?? client.PhoneNumber,
            Address = client.ResidenceAddress
                ?? client.Receiver?.Name
                ?? client.Address
        };

        db.MaintenanceRequests.Add(request);
        await db.SaveChangesAsync(ct);

        conv.LinkedMaintenanceRequestId = request.Id;
        conv.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        string? diagnoseNote = null;
        decimal? estimate = null;
        try
        {
            SubscriberFaultDiagnosisDto? diagnosis = await transparency.TryDiagnoseAsync(
                client.Id, client.NetworkId ?? networkId, actorUserId, ct);
            if (diagnosis is { Success: true, DiagnosisId: not null })
            {
                diagnoseNote = transparency.FormatDiagnosisArabic(diagnosis, null);
                try
                {
                    await faultDiagnosis.LinkToMaintenanceRequestAsync(diagnosis.DiagnosisId.Value, request.Id, ct);
                }
                catch (Exception linkEx)
                {
                    logger.LogDebug(linkEx, "link diagnosis to maintenance skipped");
                }
            }

            CustomerServiceTransparencyBrief brief = await transparency.BuildBriefAsync(
                client.Id, client.NetworkId ?? networkId, runLiveDiagnosis: false, actorUserId, ct);
            estimate = brief.SuggestedEstimateSyp
                       ?? brief.PriceQuotes.FirstOrDefault(q =>
                           string.Equals(q.Label, MaintenanceCatalog.GetDisplayName(type), StringComparison.Ordinal))
                       ?.AmountSyp;
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "diagnosis/estimate after ticket create skipped");
        }

        try
        {
            await requestNotifications.NotifyMaintenanceRequestSubmittedAsync(
                request,
                client.NetworkId ?? networkId,
                client.Name,
                client.UserName);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "تعذر إرسال تنبيه طلب الصيانة من مساعد خدمة العملاء");
        }

        await AddMessageAsync(
            conv.Id,
            CustomerServiceMessageAuthor.System,
            actorUserId,
            $"تم فتح طلب صيانة #{request.Id} ({MaintenanceCatalog.GetDisplayName(type)}).",
            suggestedAction: null,
            ct);

        var reply = new System.Text.StringBuilder();
        reply.Append("تم تسجيل طلب صيانة رقم ").Append(request.Id)
            .Append(" («").Append(MaintenanceCatalog.GetDisplayName(type)).AppendLine("»).");
        if (estimate.HasValue)
        {
            reply.Append("التقدير المالي المعلن لنوع الإجراء المحتمل: ")
                .Append(estimate.Value.ToString("N0"))
                .AppendLine(" ل.س تقريباً (قد يتغير بعد المعاينة).");
        }

        if (!string.IsNullOrWhiteSpace(diagnoseNote))
        {
            reply.AppendLine().Append(diagnoseNote);
        }

        reply.AppendLine().Append("تابع الطلب من «طلبات الصيانة» في بوابتك. للأسئلة الإضافية اكتب هنا أو اطلب موظفاً.");

        await AddMessageAsync(
            conv.Id,
            CustomerServiceMessageAuthor.Assistant,
            null,
            reply.ToString().Trim(),
            "handoff",
            ct);

        return new CustomerServiceActionResult
        {
            Ok = true,
            Message = $"تم فتح طلب الصيانة #{request.Id}",
            ConversationId = conv.Id,
            MaintenanceRequestId = request.Id,
            Detail = await GetConversationAsync(networkId, conversationId, ct)
        };
    }

    public async Task<CustomerServiceActionResult> HandoffToHumanAsync(
        int networkId,
        int conversationId,
        string actorUserId,
        string? note,
        CancellationToken ct = default)
    {
        CustomerServiceConversation? conv = await LoadScopedConversationAsync(networkId, conversationId, tracking: true, ct);
        if (conv == null)
        {
            return Fail("المحادثة غير موجودة");
        }

        conv.Status = CustomerServiceConversationStatus.WaitingHuman;
        conv.UpdatedAtUtc = DateTime.UtcNow;
        if (!string.IsNullOrWhiteSpace(note) && string.IsNullOrWhiteSpace(conv.HandoffSummary))
        {
            conv.HandoffSummary = Truncate(note.Trim(), 2000);
        }

        await db.SaveChangesAsync(ct);

        string body = "تم تحويل المحادثة لموظف بشري. المساعد الآلي متوقف حتى إغلاق أو إعادة فتح المعالجة.";
        if (!string.IsNullOrWhiteSpace(conv.HandoffSummary))
        {
            body += "\nملخص للموظف:\n" + conv.HandoffSummary;
        }
        else if (!string.IsNullOrWhiteSpace(note))
        {
            body += "\nملاحظة: " + note.Trim();
        }

        await AddMessageAsync(conv.Id, CustomerServiceMessageAuthor.System, actorUserId, body, null, ct);

        await NotifyHandoffAsync(conv, networkId, ct);

        return new CustomerServiceActionResult
        {
            Ok = true,
            Message = "تم التحويل لموظف بشري",
            ConversationId = conv.Id,
            Detail = await GetConversationAsync(networkId, conversationId, ct)
        };
    }

    public async Task<CustomerServiceActionResult> CreateSpeedChangeTicketAsync(
        int networkId,
        int conversationId,
        string actorUserId,
        int requestedProfileId,
        string? reason,
        CancellationToken ct = default)
    {
        CustomerServiceConversation? conv = await LoadScopedConversationAsync(networkId, conversationId, tracking: true, ct);
        if (conv == null)
        {
            return Fail("المحادثة غير موجودة");
        }

        if (!conv.ClientId.HasValue)
        {
            return Fail("اربط مشتركاً بالمحادثة قبل طلب تغيير السرعة");
        }

        if (conv.LinkedSpeedChangeRequestId.HasValue)
        {
            return Fail($"طلب تغيير سرعة مرتبط مسبقاً #{conv.LinkedSpeedChangeRequestId}");
        }

        Client? client = await db.Clients
            .Include(c => c.Profile)
            .FirstOrDefaultAsync(c => c.Id == conv.ClientId.Value, ct);
        if (client == null)
        {
            return Fail("المشترك غير موجود");
        }

        bool pendingExists = await db.SpeedChangeRequests.AnyAsync(
            s => s.ClientId == client.Id && s.Status == SpeedChangeRequestStatus.Pending,
            ct);
        if (pendingExists)
        {
            return Fail("لدى المشترك طلب تغيير سرعة معلّق بالفعل");
        }

        Profile? requested = await db.Profiles.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == requestedProfileId && p.IsActive && p.IsVisibleToSubscriber, ct);
        if (requested == null)
        {
            return Fail("الباقة المطلوبة غير موجودة أو غير متاحة للمشتركين");
        }

        if (!client.MikroTikServerId.HasValue
            || requested.MikroTikServerId != client.MikroTikServerId.Value)
        {
            return Fail("لا يمكن طلب باقة خارج سيرفر المشترك");
        }

        if (requested.Id == client.ProfileId)
        {
            return Fail("الباقة المطلوبة هي نفسها الباقة الحالية");
        }

        decimal? priceDiff = null;
        if (client.Profile != null)
        {
            priceDiff = requested.PriceWithVAT - client.Profile.PriceWithVAT;
        }

        var request = new SpeedChangeRequest
        {
            ClientId = client.Id,
            CurrentProfileId = client.ProfileId,
            RequestedProfileId = requested.Id,
            Reason = string.IsNullOrWhiteSpace(reason)
                ? "طلب من مساعد خدمة العملاء"
                : Truncate(reason.Trim(), 500),
            Status = SpeedChangeRequestStatus.Pending,
            RequestDate = DateTime.Now,
            PriceDifference = priceDiff
        };

        db.SpeedChangeRequests.Add(request);
        await db.SaveChangesAsync(ct);

        conv.LinkedSpeedChangeRequestId = request.Id;
        conv.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        try
        {
            await requestNotifications.NotifySpeedChangeRequestSubmittedAsync(
                request,
                client.Name,
                client.Profile?.Name,
                requested.Name,
                client.NetworkId ?? networkId);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "تعذر إرسال تنبيه طلب تغيير السرعة من مساعد خدمة العملاء");
        }

        await AddMessageAsync(
            conv.Id,
            CustomerServiceMessageAuthor.System,
            actorUserId,
            $"تم فتح طلب تغيير سرعة #{request.Id}: {(client.Profile?.Name ?? "?")} ← {requested.Name}.",
            null,
            ct);
        await AddMessageAsync(
            conv.Id,
            CustomerServiceMessageAuthor.Assistant,
            null,
            $"تم تسجيل طلب تغيير السرعة رقم {request.Id}. يمكن متابعة حالته من قائمة تغيير السرعة أو بسؤال «شو صار بالطلب؟».",
            "handoff",
            ct);

        return new CustomerServiceActionResult
        {
            Ok = true,
            Message = $"تم فتح طلب تغيير السرعة #{request.Id}",
            ConversationId = conv.Id,
            Detail = await GetConversationAsync(networkId, conversationId, ct)
        };
    }

    public async Task<CustomerServiceActionResult> ResumeAssistantAsync(
        int networkId,
        int conversationId,
        string actorUserId,
        CancellationToken ct = default)
    {
        CustomerServiceConversation? conv = await LoadScopedConversationAsync(networkId, conversationId, tracking: true, ct);
        if (conv == null)
        {
            return Fail("المحادثة غير موجودة");
        }

        if (conv.Status == CustomerServiceConversationStatus.Closed)
        {
            return Fail("المحادثة مغلقة — افتح محادثة جديدة");
        }

        conv.Status = CustomerServiceConversationStatus.Open;
        conv.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        await AddMessageAsync(
            conv.Id,
            CustomerServiceMessageAuthor.System,
            actorUserId,
            "تمت إعادة تفعيل المساعد الآلي. يمكنك متابعة الاستفسارات هنا.",
            null,
            ct);

        return new CustomerServiceActionResult
        {
            Ok = true,
            Message = "تمت إعادة المساعد",
            ConversationId = conv.Id,
            Detail = await GetConversationAsync(networkId, conversationId, ct)
        };
    }

    public async Task<CustomerServiceActionResult> GetOrStartClientPortalConversationAsync(
        int clientId,
        string actorUserId,
        CancellationToken ct = default)
    {
        Client? client = await db.Clients.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == clientId, ct);
        if (client?.NetworkId is not int networkId || networkId <= 0)
        {
            return Fail("حسابك غير مرتبط بشبكة");
        }

        CustomerServiceConversation? existing = await db.CustomerServiceConversations
            .Where(c => c.ClientId == clientId
                        && c.NetworkId == networkId
                        && c.Channel == CustomerServiceChannel.Internal
                        && c.Status != CustomerServiceConversationStatus.Closed)
            .OrderByDescending(c => c.UpdatedAtUtc)
            .FirstOrDefaultAsync(ct);

        if (existing != null)
        {
            return new CustomerServiceActionResult
            {
                Ok = true,
                Message = "محادثة نشطة",
                ConversationId = existing.Id,
                Detail = await GetClientVisibleConversationAsync(networkId, existing.Id, clientId, ct)
            };
        }

        var conv = new CustomerServiceConversation
        {
            NetworkId = networkId,
            ClientId = clientId,
            CreatedByUserId = actorUserId,
            Status = CustomerServiceConversationStatus.Open,
            Subject = "دردشة بوابة العميل",
            ContactPhone = client.PhoneNumber,
            Channel = CustomerServiceChannel.Internal,
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        };
        db.CustomerServiceConversations.Add(conv);
        await db.SaveChangesAsync(ct);

        string welcome =
            "مرحباً بك. أنا مساعد خدمة العملاء — أساعد على فهم الحالة، تشخيص العطل، تقدير التكلفة بشفافية، وفتح الطلبات عند الحاجة.";
        await AddMessageAsync(conv.Id, CustomerServiceMessageAuthor.Assistant, null, welcome, null, ct);

        CustomerServiceTransparencyBrief brief = await transparency.BuildBriefAsync(
            clientId, networkId, runLiveDiagnosis: true, actorUserId, ct);
        await AddMessageAsync(conv.Id, CustomerServiceMessageAuthor.Assistant, null, brief.CardArabic, "transparency", ct);

        return new CustomerServiceActionResult
        {
            Ok = true,
            Message = "تم فتح المحادثة",
            ConversationId = conv.Id,
            Detail = await GetClientVisibleConversationAsync(networkId, conv.Id, clientId, ct)
        };
    }

    public async Task<CustomerServiceActionResult> PostClientPortalMessageAsync(
        int clientId,
        int conversationId,
        string actorUserId,
        string body,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return Fail("اكتب رسالة أولاً");
        }

        Client? client = await db.Clients.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == clientId, ct);
        if (client?.NetworkId is not int networkId || networkId <= 0)
        {
            return Fail("حسابك غير مرتبط بشبكة");
        }

        CustomerServiceConversation? conv = await db.CustomerServiceConversations
            .Include(c => c.Client)!.ThenInclude(c => c!.Profile)
            .FirstOrDefaultAsync(
                c => c.Id == conversationId
                     && c.ClientId == clientId
                     && c.NetworkId == networkId,
                ct);
        if (conv == null)
        {
            return Fail("المحادثة غير موجودة");
        }

        if (conv.Status == CustomerServiceConversationStatus.Closed)
        {
            return Fail("المحادثة مغلقة — ابدأ محادثة جديدة من الصفحة");
        }

        string text = Truncate(body.Trim(), 4000);
        await AddMessageAsync(conv.Id, CustomerServiceMessageAuthor.Customer, actorUserId, text, null, ct);
        conv.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        if (conv.Status == CustomerServiceConversationStatus.WaitingHuman)
        {
            return new CustomerServiceActionResult
            {
                Ok = true,
                Message = "تم الإرسال — بانتظار رد الموظف",
                ConversationId = conv.Id,
                Detail = await GetClientVisibleConversationAsync(networkId, conversationId, clientId, ct)
            };
        }

        if (await aiEmployee.IsEnabledForNetworkAsync(networkId, ct))
        {
            CustomerServiceActionResult ai = await aiEmployee.HandleCustomerTurnAsync(
                networkId,
                conversationId,
                text,
                actorUserId,
                sendToExternalChannel: false,
                ct);
            if (ai.Ok)
            {
                return new CustomerServiceActionResult
                {
                    Ok = true,
                    Message = ai.Message,
                    ConversationId = conversationId,
                    Detail = await GetClientVisibleConversationAsync(networkId, conversationId, clientId, ct)
                };
            }

            logger.LogInformation("Portal AI fallback: {Message}", ai.Message);
        }

        AssistantReply reply = await BuildAssistantReplyAsync(conv, text, ct);
        await AddMessageAsync(conv.Id, CustomerServiceMessageAuthor.Assistant, null, reply.Body, reply.SuggestedAction, ct);
        conv.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        return new CustomerServiceActionResult
        {
            Ok = true,
            Message = "تم الرد",
            ConversationId = conv.Id,
            Detail = await GetClientVisibleConversationAsync(networkId, conversationId, clientId, ct)
        };
    }

    private async Task<CustomerServiceConversationDetail?> GetClientVisibleConversationAsync(
        int networkId,
        int conversationId,
        int clientId,
        CancellationToken ct)
    {
        CustomerServiceConversationDetail? detail = await GetConversationAsync(networkId, conversationId, ct);
        if (detail == null || detail.ClientId != clientId)
        {
            return null;
        }

        IReadOnlyList<CustomerServiceMessageItem> visible = detail.Messages
            .Where(m =>
                m.Author is CustomerServiceMessageAuthor.Customer
                    or CustomerServiceMessageAuthor.Assistant
                    or CustomerServiceMessageAuthor.Employee
                || (m.Author == CustomerServiceMessageAuthor.System
                    && !m.IsDraft
                    && !string.Equals(m.SuggestedAction, "copilot", StringComparison.OrdinalIgnoreCase)
                    && !m.Body.StartsWith("[اقتراح", StringComparison.Ordinal)
                    && !m.Body.StartsWith("[مسودة", StringComparison.Ordinal)))
            .Where(m => !m.IsDraft
                        && !string.Equals(m.SuggestedAction, "draft", StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(m.SuggestedAction, "copilot", StringComparison.OrdinalIgnoreCase)
                        && !m.Body.StartsWith("[مسودة", StringComparison.Ordinal)
                        && !m.Body.StartsWith("[اقتراح", StringComparison.Ordinal))
            .ToList();

        return new CustomerServiceConversationDetail
        {
            Id = detail.Id,
            Status = detail.Status,
            Subject = detail.Subject,
            ContactPhone = detail.ContactPhone,
            NetworkId = detail.NetworkId,
            ClientId = detail.ClientId,
            ClientName = detail.ClientName,
            ClientUserName = detail.ClientUserName,
            ClientPhone = detail.ClientPhone,
            ClientTelegramChatId = detail.ClientTelegramChatId,
            ClientIsActive = detail.ClientIsActive,
            ClientProfileId = detail.ClientProfileId,
            ClientProfileName = detail.ClientProfileName,
            AccountExpirationDate = detail.AccountExpirationDate,
            LastSeenOnlineUtc = detail.LastSeenOnlineUtc,
            IsConnected = detail.IsConnected,
            LiveReady = detail.LiveReady,
            OfflineLabel = detail.OfflineLabel,
            LinkedMaintenanceRequestId = detail.LinkedMaintenanceRequestId,
            LinkedMaintenanceStatus = detail.LinkedMaintenanceStatus,
            LinkedSpeedChangeRequestId = detail.LinkedSpeedChangeRequestId,
            LinkedSpeedChangeStatus = detail.LinkedSpeedChangeStatus,
            Channel = detail.Channel,
            ExternalThreadId = detail.ExternalThreadId,
            IsProactive = detail.IsProactive,
            ActiveAiAgentId = detail.ActiveAiAgentId,
            ActiveAiAgentName = detail.ActiveAiAgentName,
            ActiveAiAgentRoleLabel = detail.ActiveAiAgentRoleLabel,
            IntentCategory = detail.IntentCategory,
            IntentLabel = detail.IntentLabel,
            Priority = detail.Priority,
            HandoffSummary = null,
            CanSendTelegram = false,
            CanSendWhatsApp = false,
            VoiceChatEnabled = detail.VoiceChatEnabled,
            AvailableProfiles = [],
            Messages = visible,
            Transparency = detail.ClientId.HasValue
                ? await transparency.BuildBriefAsync(
                    detail.ClientId.Value, networkId, runLiveDiagnosis: false, actorUserId: null, ct)
                : null
        };
    }

    public async Task<CustomerServiceActionResult> ApplyClientPortalAssistActionAsync(
        int clientId,
        int conversationId,
        string actorUserId,
        string action,
        CancellationToken ct = default)
    {
        Client? client = await db.Clients.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == clientId, ct);
        if (client?.NetworkId is not int networkId || networkId <= 0)
        {
            return Fail("حسابك غير مرتبط بشبكة");
        }

        CustomerServiceConversation? conv = await db.CustomerServiceConversations
            .FirstOrDefaultAsync(
                c => c.Id == conversationId && c.ClientId == clientId && c.NetworkId == networkId, ct);
        if (conv == null)
        {
            return Fail("المحادثة غير موجودة");
        }

        if (conv.Status == CustomerServiceConversationStatus.Closed)
        {
            return Fail("المحادثة مغلقة — ابدأ محادثة جديدة");
        }

        string normalized = (action ?? "").Trim().ToLowerInvariant();
        if (normalized is "diagnose" or "diagnosis" or "تشخيص")
        {
            await AddMessageAsync(
                conv.Id, CustomerServiceMessageAuthor.Customer, actorUserId,
                "أريد تشخيصاً شفافاً لحالة الخط الآن.", null, ct);

            SubscriberFaultDiagnosisDto? diagnosis = await transparency.TryDiagnoseAsync(
                clientId, networkId, actorUserId, ct);
            CustomerServiceTransparencyBrief brief = await transparency.BuildBriefAsync(
                clientId, networkId, runLiveDiagnosis: false, actorUserId, ct);

            string body;
            if (diagnosis == null)
            {
                body = brief.CardArabic + "\n\nتعذر إكمال التشخيص الفني اللحظي الآن. يمكنك إعادة المحاولة أو فتح طلب صيانة.";
            }
            else
            {
                body = transparency.FormatDiagnosisArabic(diagnosis, brief.SuggestedEstimateSyp)
                       + "\n\n" + brief.CardArabic;
            }

            await AddMessageAsync(conv.Id, CustomerServiceMessageAuthor.Assistant, null, body, "diagnose", ct);
            conv.UpdatedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            return new CustomerServiceActionResult
            {
                Ok = true,
                Message = "تم عرض التشخيص",
                ConversationId = conv.Id,
                Detail = await GetClientVisibleConversationAsync(networkId, conversationId, clientId, ct)
            };
        }

        if (normalized is "estimate" or "pricing" or "تقدير" or "اسعار" or "أسعار")
        {
            await AddMessageAsync(
                conv.Id, CustomerServiceMessageAuthor.Customer, actorUserId,
                "كم تتكلف الزيارة أو الإصلاح تقريباً؟", null, ct);

            CustomerServiceTransparencyBrief brief = await transparency.BuildBriefAsync(
                clientId, networkId, runLiveDiagnosis: false, actorUserId, ct);
            string body = transparency.FormatEstimatesArabic(brief.PriceQuotes, brief.SuggestedMaintenanceLabel);
            if (brief.RenewalPriceWithVat.HasValue)
            {
                body += $"\n\nتجديد الباقة الحالية ({brief.ProfileName}): {brief.RenewalPriceWithVat.Value:N0} ل.س — رصيدك {brief.WalletBalance:N0} ل.س.";
            }

            await AddMessageAsync(conv.Id, CustomerServiceMessageAuthor.Assistant, null, body, "estimate", ct);
            conv.UpdatedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            return new CustomerServiceActionResult
            {
                Ok = true,
                Message = "تم عرض التقدير المالي",
                ConversationId = conv.Id,
                Detail = await GetClientVisibleConversationAsync(networkId, conversationId, clientId, ct)
            };
        }

        if (normalized is "create_ticket" or "ticket" or "صيانة")
        {
            if (conv.Status == CustomerServiceConversationStatus.WaitingHuman)
            {
                return Fail("المحادثة بانتظار موظف — أكمل معه أو ابدأ محادثة جديدة");
            }

            await AddMessageAsync(
                conv.Id, CustomerServiceMessageAuthor.Customer, actorUserId,
                "أريد فتح طلب صيانة مع تقدير التكلفة إن أمكن.", null, ct);

            CustomerServiceActionResult ticket = await CreateMaintenanceTicketAsync(
                networkId, conversationId, actorUserId, "طلب من بوابة العميل عبر الدعم المباشر", ct);
            return new CustomerServiceActionResult
            {
                Ok = ticket.Ok,
                Message = ticket.Message,
                ConversationId = conversationId,
                MaintenanceRequestId = ticket.MaintenanceRequestId,
                Detail = await GetClientVisibleConversationAsync(networkId, conversationId, clientId, ct)
            };
        }

        if (normalized is "handoff" or "human" or "موظف")
        {
            await AddMessageAsync(
                conv.Id, CustomerServiceMessageAuthor.Customer, actorUserId,
                "أريد التحدث مع موظف بشري.", null, ct);
            CustomerServiceActionResult handoff = await HandoffToHumanAsync(
                networkId, conversationId, actorUserId, "طلب مشترك من بوابة العميل", ct);
            return new CustomerServiceActionResult
            {
                Ok = handoff.Ok,
                Message = handoff.Message,
                ConversationId = conversationId,
                Detail = await GetClientVisibleConversationAsync(networkId, conversationId, clientId, ct)
            };
        }

        return Fail("إجراء غير معروف");
    }

    public async Task<CustomerServiceActionResult> CloseConversationAsync(
        int networkId,
        int conversationId,
        string actorUserId,
        CancellationToken ct = default)
    {
        CustomerServiceConversation? conv = await LoadScopedConversationAsync(networkId, conversationId, tracking: true, ct);
        if (conv == null)
        {
            return Fail("المحادثة غير موجودة");
        }

        conv.Status = CustomerServiceConversationStatus.Closed;
        conv.ClosedAtUtc = DateTime.UtcNow;
        conv.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        await AddMessageAsync(
            conv.Id,
            CustomerServiceMessageAuthor.System,
            actorUserId,
            "تم إغلاق المحادثة.",
            null,
            ct);

        return new CustomerServiceActionResult
        {
            Ok = true,
            Message = "تم الإغلاق",
            ConversationId = conv.Id,
            Detail = await GetConversationAsync(networkId, conversationId, ct)
        };
    }

    private async Task NotifyHandoffAsync(CustomerServiceConversation conv, int networkId, CancellationToken ct)
    {
        try
        {
            List<int> scope = await PricingChargeHelper.GetCompanyScopeNetworkIdsForSelectedAsync(db, networkId, ct);
            List<string> recipients = await db.Users
                .AsNoTracking()
                .Where(u => u.NetworkId.HasValue
                            && scope.Contains(u.NetworkId.Value)
                            && u.EmployeeDepartment == EmployeeDepartment.CustomerService)
                .Select(u => u.Id)
                .ToListAsync(ct);

            if (recipients.Count == 0)
            {
                return;
            }

            string clientLabel = conv.ClientId.HasValue ? $"مشترك #{conv.ClientId}" : (conv.ContactPhone ?? "بدون مشترك");
            DateTime now = DateTime.Now;
            List<UserNotification> rows = recipients
                .Where(id => !string.Equals(id, conv.CreatedByUserId, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(userId => new UserNotification
                {
                    Key = $"CustomerServiceHandoff:{conv.Id}:{userId}:{Guid.NewGuid():N}",
                    UserId = userId,
                    NetworkId = networkId,
                    Type = NotificationType.CustomerServiceHandoff,
                    Title = "محادثة خدمة عملاء تحتاج موظفاً",
                    Message = $"المحادثة #{conv.Id} ({clientLabel}) بانتظار متابعة بشرية.",
                    CreatedAt = now,
                    IsRead = false
                })
                .ToList();

            if (rows.Count == 0)
            {
                return;
            }

            db.UserNotifications.AddRange(rows);
            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "تعذر إشعار موظفي خدمة العملاء عند التحويل");
        }
    }

    private async Task<CustomerServiceConversation?> LoadScopedConversationAsync(
        int networkId,
        int conversationId,
        bool tracking,
        CancellationToken ct)
    {
        List<int> scope = await PricingChargeHelper.GetCompanyScopeNetworkIdsForSelectedAsync(db, networkId, ct);
        IQueryable<CustomerServiceConversation> q = tracking
            ? db.CustomerServiceConversations
            : db.CustomerServiceConversations.AsNoTracking();

        return await q
            .Include(c => c.Client)!.ThenInclude(c => c!.Profile)
            .Include(c => c.ActiveAiAgent)
            .FirstOrDefaultAsync(c => c.Id == conversationId && scope.Contains(c.NetworkId), ct);
    }

    private async Task<CustomerServiceConversationDetail> ToDetailAsync(
        CustomerServiceConversation conv,
        CancellationToken ct)
    {
        var messageRows = await db.CustomerServiceMessages
            .AsNoTracking()
            .Where(m => m.ConversationId == conv.Id)
            .OrderBy(m => m.CreatedAtUtc)
            .Select(m => new
            {
                m.Id,
                m.Author,
                m.Body,
                m.SuggestedAction,
                m.CreatedAtUtc,
                AgentName = m.AiAgent != null ? m.AiAgent.DisplayName : null
            })
            .ToListAsync(ct);

        List<CustomerServiceMessageItem> messages = messageRows.Select(m => new CustomerServiceMessageItem
        {
            Id = m.Id,
            Author = m.Author,
            Body = m.Body,
            SuggestedAction = m.SuggestedAction,
            CreatedAtUtc = m.CreatedAtUtc,
            AiAgentName = m.AgentName,
            IsDraft = string.Equals(m.SuggestedAction, "draft", StringComparison.OrdinalIgnoreCase)
        }).ToList();

        bool liveReady = false;
        bool? isConnected = null;
        string? offlineLabel = null;
        List<CustomerServiceProfileOption> profiles = [];
        string? maintenanceStatus = null;
        string? speedStatus = null;

        if (conv.LinkedMaintenanceRequestId.HasValue)
        {
            MaintenanceRequestStatus? st = await db.MaintenanceRequests
                .AsNoTracking()
                .Where(m => m.Id == conv.LinkedMaintenanceRequestId.Value)
                .Select(m => (MaintenanceRequestStatus?)m.Status)
                .FirstOrDefaultAsync(ct);
            if (st.HasValue)
            {
                maintenanceStatus = FormatMaintenanceStatus(st.Value);
            }
        }

        if (conv.LinkedSpeedChangeRequestId.HasValue)
        {
            SpeedChangeRequestStatus? st = await db.SpeedChangeRequests
                .AsNoTracking()
                .Where(s => s.Id == conv.LinkedSpeedChangeRequestId.Value)
                .Select(s => (SpeedChangeRequestStatus?)s.Status)
                .FirstOrDefaultAsync(ct);
            if (st.HasValue)
            {
                speedStatus = FormatSpeedStatus(st.Value);
            }
        }

        if (conv.Client != null)
        {
            ClientLiveSessionInfo live = await clientListQuery.GetClientLiveSessionAsync(
                conv.NetworkId,
                conv.Client,
                forceRefresh: false,
                ct);
            liveReady = live.Ready;
            isConnected = live.Ready ? live.IsConnected : null;
            if (live.Ready)
            {
                offlineLabel = ClientOfflineDuration.FormatArabicLabel(
                    conv.Client.IsActive,
                    live.IsConnected,
                    conv.Client.LastSeenOnlineUtc);
            }

            if (conv.Client.MikroTikServerId.HasValue)
            {
                int serverId = conv.Client.MikroTikServerId.Value;
                int currentProfileId = conv.Client.ProfileId;
                profiles = await db.Profiles
                    .AsNoTracking()
                    .Where(p => p.IsActive
                                && p.IsVisibleToSubscriber
                                && p.MikroTikServerId == serverId
                                && p.Id != currentProfileId)
                    .OrderBy(p => p.Price)
                    .Select(p => new CustomerServiceProfileOption
                    {
                        Id = p.Id,
                        Name = p.Name ?? ("#" + p.Id),
                        Price = p.Price
                    })
                    .Take(40)
                    .ToListAsync(ct);
            }
        }

        return new CustomerServiceConversationDetail
        {
            Id = conv.Id,
            Status = conv.Status,
            Subject = conv.Subject,
            ContactPhone = conv.ContactPhone,
            NetworkId = conv.NetworkId,
            ClientId = conv.ClientId,
            ClientName = conv.Client?.Name,
            ClientUserName = conv.Client?.UserName,
            ClientPhone = conv.Client?.PhoneNumber,
            ClientTelegramChatId = conv.Client?.TelegramChatId,
            ClientIsActive = conv.Client?.IsActive,
            ClientProfileId = conv.Client?.ProfileId,
            ClientProfileName = conv.Client?.Profile?.Name,
            AccountExpirationDate = conv.Client?.AccountExpirationDate,
            LastSeenOnlineUtc = conv.Client?.LastSeenOnlineUtc,
            IsConnected = isConnected,
            LiveReady = liveReady,
            OfflineLabel = offlineLabel,
            LinkedMaintenanceRequestId = conv.LinkedMaintenanceRequestId,
            LinkedMaintenanceStatus = maintenanceStatus,
            LinkedSpeedChangeRequestId = conv.LinkedSpeedChangeRequestId,
            LinkedSpeedChangeStatus = speedStatus,
            Channel = conv.Channel,
            ExternalThreadId = conv.ExternalThreadId,
            IsProactive = conv.IsProactive,
            ActiveAiAgentId = conv.ActiveAiAgentId,
            ActiveAiAgentName = conv.ActiveAiAgent?.DisplayName,
            ActiveAiAgentRoleLabel = conv.ActiveAiAgent != null
                ? CustomerServiceIntentRouter.RoleLabelArabic(conv.ActiveAiAgent.Role)
                : null,
            IntentCategory = conv.IntentCategory,
            IntentLabel = conv.IntentCategory.HasValue
                ? CustomerServiceIntentRouter.IntentLabelArabic(conv.IntentCategory.Value)
                : null,
            Priority = conv.Priority,
            HandoffSummary = conv.HandoffSummary,
            CanSendTelegram = !string.IsNullOrWhiteSpace(conv.Client?.TelegramChatId)
                             || (!string.IsNullOrWhiteSpace(conv.ExternalThreadId)
                                 && conv.Channel == CustomerServiceChannel.Telegram),
            CanSendWhatsApp = PhoneHasDigits(conv.Client?.PhoneNumber)
                              || (!string.IsNullOrWhiteSpace(conv.ExternalThreadId)
                                  && conv.Channel == CustomerServiceChannel.WhatsApp),
            VoiceChatEnabled = await IsVoiceChatEnabledAsync(conv.NetworkId, ct),
            AvailableProfiles = profiles,
            Messages = messages
        };
    }

    private async Task<bool> IsVoiceChatEnabledAsync(int networkId, CancellationToken ct)
    {
        List<int> scope = await PricingChargeHelper.GetCompanyScopeNetworkIdsForSelectedAsync(db, networkId, ct);
        int companyId = scope.Count > 0 ? scope[0] : networkId;
        NetworkCustomerServiceSettings? settings = await db.NetworkCustomerServiceSettings.AsNoTracking()
            .FirstOrDefaultAsync(s => s.NetworkId == companyId, ct);
        return settings is { AiVoiceChatEnabled: true, AiEmployeeEnabled: true };
    }

    private static bool PhoneHasDigits(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return false;
        }

        foreach (char c in phone)
        {
            if (char.IsDigit(c))
            {
                return true;
            }
        }

        return false;
    }

    private async Task AddMessageAsync(
        int conversationId,
        CustomerServiceMessageAuthor author,
        string? authorUserId,
        string body,
        string? suggestedAction,
        CancellationToken ct)
    {
        db.CustomerServiceMessages.Add(new CustomerServiceMessage
        {
            ConversationId = conversationId,
            Author = author,
            AuthorUserId = authorUserId,
            Body = body,
            SuggestedAction = suggestedAction,
            CreatedAtUtc = DateTime.UtcNow
        });

        CustomerServiceConversation? conv = await db.CustomerServiceConversations
            .FirstOrDefaultAsync(c => c.Id == conversationId, ct);
        if (conv != null)
        {
            conv.UpdatedAtUtc = DateTime.UtcNow;
        }

        await db.SaveChangesAsync(ct);
    }

    private async Task<ClientLookupResult> LookupClientsAsync(
        IReadOnlyList<int> scopeNetworkIds,
        string? query,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return new ClientLookupResult([], null);
        }

        string input = query.Trim();
        string digits = LoginIdentityResolver.DigitsOnly(input);

        List<Client> byUser = await db.Clients
            .AsNoTracking()
            .Where(c => c.NetworkId.HasValue
                        && scopeNetworkIds.Contains(c.NetworkId.Value)
                        && c.UserName != null
                        && c.UserName.ToLower() == input.ToLower())
            .OrderBy(c => c.Id)
            .Take(10)
            .ToListAsync(ct);

        if (byUser.Count == 1)
        {
            return new ClientLookupResult([], byUser[0]);
        }

        if (byUser.Count > 1)
        {
            return new ClientLookupResult(
                byUser.Select(ToMatch).ToList(),
                null);
        }

        if (digits.Length < 8)
        {
            List<Client> contains = await db.Clients
                .AsNoTracking()
                .Where(c => c.NetworkId.HasValue
                            && scopeNetworkIds.Contains(c.NetworkId.Value)
                            && ((c.UserName != null && c.UserName.Contains(input))
                                || (c.Name != null && c.Name.Contains(input))
                                || (c.PhoneNumber != null && c.PhoneNumber.Contains(input))))
                .OrderBy(c => c.Id)
                .Take(10)
                .ToListAsync(ct);

            return contains.Count == 1
                ? new ClientLookupResult([], contains[0])
                : new ClientLookupResult(contains.Select(ToMatch).ToList(), null);
        }

        string[] tokens = LoginIdentityResolver.PhoneSearchTokens(digits);
        string t0 = tokens[0];
        string t1 = tokens.Length > 1 ? tokens[1] : t0;
        string t2 = tokens.Length > 2 ? tokens[2] : t0;
        string t3 = tokens.Length > 3 ? tokens[3] : t0;

        List<Client> phoneCandidates = await db.Clients
            .AsNoTracking()
            .Where(c => c.NetworkId.HasValue
                        && scopeNetworkIds.Contains(c.NetworkId.Value)
                        && c.PhoneNumber != null
                        && c.PhoneNumber != ""
                        && (c.PhoneNumber.Contains(t0)
                            || c.PhoneNumber.Contains(t1)
                            || c.PhoneNumber.Contains(t2)
                            || c.PhoneNumber.Contains(t3)))
            .Take(40)
            .ToListAsync(ct);

        List<Client> matched = phoneCandidates
            .Where(c => LoginIdentityResolver.PhonesMatch(LoginIdentityResolver.DigitsOnly(c.PhoneNumber), digits))
            .OrderBy(c => c.Id)
            .Take(10)
            .ToList();

        return matched.Count == 1
            ? new ClientLookupResult([], matched[0])
            : new ClientLookupResult(matched.Select(ToMatch).ToList(), null);
    }

    private static CustomerServiceClientMatch ToMatch(Client c) => new()
    {
        Id = c.Id,
        Name = c.Name,
        UserName = c.UserName,
        PhoneNumber = c.PhoneNumber
    };

    private static string BuildWelcomeMessage(ClientLookupResult lookup)
    {
        if (lookup.Exact != null)
        {
            return $"مرحباً. تم التعرف على المشترك «{lookup.Exact.Name}» ({lookup.Exact.UserName}).\n"
                   + "اكتب استفسار العميل (انقطاع، تجديد، بطء…) وسأفحص الحالة وأقترح الخطوة التالية.";
        }

        if (lookup.Ambiguous.Count > 1)
        {
            return "مرحباً. وُجد أكثر من مشترك مطابق. اختر المشترك من القائمة ثم أرسل الاستفسار.";
        }

        return "مرحباً. أنا مساعد خدمة العملاء.\n"
               + "اربط مشتركاً برقم الجوال أو اسم المستخدم، أو اكتب الاستفسار مباشرة بعد الربط.\n"
               + "أستطيع فحص: حالة الاشتراك، الاتصال الحي، مدة الانقطاع، وتاريخ الانتهاء — وفتح طلب صيانة عند الحاجة.";
    }

    private async Task<AssistantReply> BuildAssistantReplyAsync(
        CustomerServiceConversation conv,
        string employeeText,
        CancellationToken ct)
    {
        string normalized = Normalize(employeeText);
        CsIntent intent = DetectIntent(normalized);

        if (intent == CsIntent.Handoff)
        {
            return new AssistantReply(
                "حسناً. استخدم زر «تحويل لموظف» لنقل المحادثة لمتابعة بشرية، أو اكتب تفاصيل إضافية أولاً.",
                "handoff");
        }

        if (intent == CsIntent.CreateTicket)
        {
            if (!conv.ClientId.HasValue)
            {
                return new AssistantReply(
                    "لفتح طلب صيانة يجب ربط مشترك أولاً (بالجوال أو اسم المستخدم).",
                    null);
            }

            return new AssistantReply(
                "يبدو أن العميل يحتاج تدخلاً فنياً. اضغط «فتح طلب صيانة» لتسجيل الطلب فوراً، أو صِف المشكلة أكثر.",
                "create_ticket");
        }

        if (intent == CsIntent.SpeedChange)
        {
            if (!conv.ClientId.HasValue)
            {
                return new AssistantReply("لطلب تغيير السرعة يجب ربط مشترك أولاً.", null);
            }

            return new AssistantReply(
                "لتغيير الباقة: اختر الباقة المطلوبة من القائمة الجانبية ثم اضغط «طلب تغيير سرعة».",
                "create_speed");
        }

        if (!conv.ClientId.HasValue)
        {
            return new AssistantReply(
                "لم يُربط مشترك بعد. ابحث بالجوال أو اسم المستخدم من أعلى الصفحة، ثم أعد إرسال الاستفسار.",
                null);
        }

        Client? client = await db.Clients.AsNoTracking().FirstOrDefaultAsync(c => c.Id == conv.ClientId.Value, ct);
        if (client == null)
        {
            return new AssistantReply("تعذر تحميل بيانات المشترك.", null);
        }

        if (intent == CsIntent.RequestStatus)
        {
            string statusText = await BuildLinkedRequestsStatusAsync(conv, ct);
            return new AssistantReply(statusText, null);
        }

        string statusCard = await BuildClientStatusCardAsync(client, conv.NetworkId, ct);

        return intent switch
        {
            CsIntent.Outage => new AssistantReply(
                statusCard + "\n\n" + BuildOutageAdvice(client, statusCard),
                SuggestTicketIfNeeded(client, statusCard)),
            CsIntent.Renewal => new AssistantReply(
                statusCard + "\n\n" + BuildRenewalAdvice(client),
                null),
            CsIntent.Slow => new AssistantReply(
                statusCard + "\n\nيبدو أن الشكوى عن بطء. تحقق من الباقة الحالية مع العميل، واقترح إعادة تشغيل الراوتر. إن استمر البطء يمكن فتح طلب صيانة أو طلب تغيير سرعة من الشريط الجانبي.",
                "create_ticket"),
            _ => new AssistantReply(
                statusCard + "\n\nيمكنني المساعدة في: انقطاع، تجديد، بطء، حالة الطلب، فتح صيانة، أو تغيير سرعة. اكتب نوع المشكلة بوضوح.",
                "create_ticket")
        };
    }

    private async Task<string> BuildLinkedRequestsStatusAsync(
        CustomerServiceConversation conv,
        CancellationToken ct)
    {
        var lines = new List<string> { "متابعة الطلبات المرتبطة بهذه المحادثة:" };

        if (conv.LinkedMaintenanceRequestId.HasValue)
        {
            var row = await db.MaintenanceRequests.AsNoTracking()
                .Where(m => m.Id == conv.LinkedMaintenanceRequestId.Value)
                .Select(m => new { m.Id, m.Status, m.Type, m.RequestDate })
                .FirstOrDefaultAsync(ct);
            if (row != null)
            {
                lines.Add(
                    $"• صيانة #{row.Id}: {FormatMaintenanceStatus(row.Status)} — {MaintenanceCatalog.GetDisplayName(row.Type)} (منذ {row.RequestDate:yyyy/MM/dd})");
            }
        }
        else
        {
            lines.Add("• لا يوجد طلب صيانة مرتبط بالمحادثة.");
        }

        if (conv.LinkedSpeedChangeRequestId.HasValue)
        {
            var row = await db.SpeedChangeRequests.AsNoTracking()
                .Where(s => s.Id == conv.LinkedSpeedChangeRequestId.Value)
                .Select(s => new { s.Id, s.Status, s.RequestDate })
                .FirstOrDefaultAsync(ct);
            if (row != null)
            {
                lines.Add(
                    $"• تغيير سرعة #{row.Id}: {FormatSpeedStatus(row.Status)} (منذ {row.RequestDate:yyyy/MM/dd})");
            }
        }
        else
        {
            lines.Add("• لا يوجد طلب تغيير سرعة مرتبط بالمحادثة.");
        }

        if (conv.ClientId.HasValue)
        {
            int pendingMaint = await db.MaintenanceRequests.CountAsync(
                m => m.ClientId == conv.ClientId.Value
                     && (m.Status == MaintenanceRequestStatus.Pending
                         || m.Status == MaintenanceRequestStatus.Accepted
                         || m.Status == MaintenanceRequestStatus.InProgress),
                ct);
            int pendingSpeed = await db.SpeedChangeRequests.CountAsync(
                s => s.ClientId == conv.ClientId.Value && s.Status == SpeedChangeRequestStatus.Pending,
                ct);
            lines.Add($"• إجمالي طلبات المشترك المفتوحة: صيانة {pendingMaint} · سرعة {pendingSpeed}");
        }

        return string.Join("\n", lines);
    }

    private static string FormatMaintenanceStatus(MaintenanceRequestStatus status) => status switch
    {
        MaintenanceRequestStatus.Pending => "قيد الانتظار",
        MaintenanceRequestStatus.Accepted => "مقبول",
        MaintenanceRequestStatus.InProgress => "قيد التنفيذ",
        MaintenanceRequestStatus.Completed => "مكتمل",
        MaintenanceRequestStatus.Rejected => "مرفوض",
        MaintenanceRequestStatus.Cancelled => "ملغي",
        _ => status.ToString()
    };

    private static string FormatSpeedStatus(SpeedChangeRequestStatus status) => status switch
    {
        SpeedChangeRequestStatus.Pending => "قيد الانتظار",
        SpeedChangeRequestStatus.Approved => "موافق عليه",
        SpeedChangeRequestStatus.Rejected => "مرفوض",
        SpeedChangeRequestStatus.Implemented => "تم التنفيذ",
        SpeedChangeRequestStatus.Cancelled => "ملغي",
        _ => status.ToString()
    };

    private async Task<string> BuildClientStatusCardAsync(Client client, int networkId, CancellationToken ct)
    {
        ClientLiveSessionInfo live = await clientListQuery.GetClientLiveSessionAsync(
            networkId,
            client,
            forceRefresh: false,
            ct);

        string active = client.IsActive ? "نشط" : "معطّل";
        string exp = client.AccountExpirationDate.HasValue
            ? client.AccountExpirationDate.Value.ToString("yyyy/MM/dd")
            : "غير محدد";
        string conn;
        if (!live.Ready)
        {
            conn = "جاري التحقق من الاتصال الحي…";
        }
        else if (live.IsConnected)
        {
            conn = "متصل الآن" + (string.IsNullOrEmpty(live.ConnectedServersDisplay)
                ? string.Empty
                : $" على {live.ConnectedServersDisplay}");
        }
        else
        {
            string age = ClientOfflineDuration.FormatArabicLabel(client.IsActive, false, client.LastSeenOnlineUtc);
            conn = string.IsNullOrEmpty(age) ? "غير متصل" : $"غير متصل · {age}";
        }

        return $"حالة المشترك «{client.Name}» ({client.UserName}):\n"
               + $"• الحساب: {active}\n"
               + $"• الانتهاء: {exp}\n"
               + $"• الاتصال: {conn}";
    }

    private static string BuildOutageAdvice(Client client, string statusCard)
    {
        if (!client.IsActive)
        {
            return "الحساب معطّل — غالباً السبب إداري/انتهاء اشتراك وليس عطلاً فنياً. وجّه العميل للتجديد أولاً.";
        }

        if (client.AccountExpirationDate.HasValue
            && client.AccountExpirationDate.Value.Date < DateTime.Now.Date)
        {
            return "الاشتراك منتهٍ حسب التاريخ الظاهر. التجديد يعيد الخدمة في أغلب الحالات دون صيانة.";
        }

        if (statusCard.Contains("متصل الآن", StringComparison.Ordinal))
        {
            return "المشترك متصل على الشبكة حالياً. إن كان لا يفتح المواقع فالمشكلة قد تكون في جهازه/الراوتر المنزلي — اقترح إعادة التشغيل، أو افتح طلب صيانة إن استمرت.";
        }

        return "المشترك غير متصل على PPP. إن استمر الانقطاع بعد التحقق من الكهرباء والكابل، افتح طلب صيانة.";
    }

    private static string BuildRenewalAdvice(Client client)
    {
        if (client.AccountExpirationDate.HasValue)
        {
            DateTime exp = client.AccountExpirationDate.Value.Date;
            int days = (exp - DateTime.Now.Date).Days;
            if (days < 0)
            {
                return $"الاشتراك منتهٍ منذ {Math.Abs(days)} يوم. وجّه العميل لنقطة التحصيل أو بوابة التجديد.";
            }

            if (days == 0)
            {
                return "الاشتراك ينتهي اليوم. يُفضّل التجديد فوراً لتجنب انقطاع الخدمة.";
            }

            return $"يتبقى {days} يوم على الانتهاء ({exp:yyyy/MM/dd}). يمكن التجديد من نقطة التحصيل أو بوابة العميل.";
        }

        return "لا يوجد تاريخ انتهاء مسجّل على الحساب. راجع ملف المشترك أو التجديد اليدوي.";
    }

    private static string? SuggestTicketIfNeeded(Client client, string statusCard)
    {
        if (!client.IsActive)
        {
            return null;
        }

        if (client.AccountExpirationDate.HasValue
            && client.AccountExpirationDate.Value.Date < DateTime.Now.Date)
        {
            return null;
        }

        if (statusCard.Contains("غير متصل", StringComparison.Ordinal))
        {
            return "create_ticket";
        }

        return "create_ticket";
    }

    private static CsIntent DetectIntent(string normalized)
    {
        if (ContainsAny(normalized, "تحويل", "موظف بشري", "بشري", "handoff", "انسان", "إنسان"))
        {
            return CsIntent.Handoff;
        }

        if (ContainsAny(normalized, "شو صار", "شو وضع", "حالة الطلب", "متابعة الطلب", "وضع الطلب", "رقم الطلب", "طلبي"))
        {
            return CsIntent.RequestStatus;
        }

        if (ContainsAny(normalized, "تغيير سرعه", "تغيير سرعة", "تغيير باقه", "تغيير باقة", "ترقية", "باقة اسرع", "باقة أسرع"))
        {
            return CsIntent.SpeedChange;
        }

        if (ContainsAny(normalized, "طلب صيانه", "طلب صيانة", "افتح طلب", "زيارة فني", "صيانه", "صيانة"))
        {
            return CsIntent.CreateTicket;
        }

        if (ContainsAny(normalized, "تجديد", "منتهي", "انتهاء", "صلاحية", "اشتراك", "فاتورة", "دفع"))
        {
            return CsIntent.Renewal;
        }

        if (ContainsAny(normalized, "بطء", "بطيء", "ثقل", "ضعيف"))
        {
            return CsIntent.Slow;
        }

        if (ContainsAny(normalized, "انقطاع", "ما في نت", "مافي نت", "لا يوجد انترنت", "لا يوجد إنترنت",
                "نت قاطع", "غير متصل", "قاطع", "ما بيفتح", "ما بشتغل", "عطل"))
        {
            return CsIntent.Outage;
        }

        return CsIntent.General;
    }

    private static bool ContainsAny(string hay, params string[] needles) =>
        needles.Any(n => hay.Contains(n, StringComparison.Ordinal));

    private static string Normalize(string text) =>
        text.Trim()
            .Replace('أ', 'ا')
            .Replace('إ', 'ا')
            .Replace('آ', 'ا')
            .Replace('ة', 'ه')
            .Replace('ى', 'ي')
            .ToLowerInvariant();

    private static string Truncate(string? value, int max)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        return value.Length <= max ? value : value[..max] + "…";
    }

    private static CustomerServiceActionResult Fail(string message) => new()
    {
        Ok = false,
        Message = message
    };

    private sealed record ClientLookupResult(
        IReadOnlyList<CustomerServiceClientMatch> Ambiguous,
        Client? Exact);

    private sealed record AssistantReply(string Body, string? SuggestedAction);

    private enum CsIntent
    {
        General,
        Outage,
        Renewal,
        Slow,
        CreateTicket,
        SpeedChange,
        RequestStatus,
        Handoff
    }
}
