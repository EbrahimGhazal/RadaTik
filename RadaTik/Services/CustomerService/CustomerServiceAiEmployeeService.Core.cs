using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RadaTik.Data;
using RadaTik.Helpers;
using RadaTik.Models;
using RadaTik.Services.Clients;

namespace RadaTik.Services.CustomerService;

public sealed partial class CustomerServiceAiEmployeeService(
    ApplicationDbContext db,
    IHttpClientFactory httpClientFactory,
    IOptions<CustomerServiceAiOptions> globalOptions,
    IConfiguration configuration,
    IClientListQueryService clientListQuery,
    IServiceScopeFactory scopeFactory,
    RenewalReminderOutboundService outbound,
    ICustomerServiceAiTeamService aiTeam,
    ICustomerServiceTransparencyService transparency,
    ICustomerServiceSocialPostService socialPosts,
    ICustomerServiceAiTechnicalReportService technicalReports,
    ICustomerServiceAiStudyReportService studyReports,
    ICustomerServiceMikroTikScriptService mikroTikScripts,
    ILogger<CustomerServiceAiEmployeeService> logger)
    : ICustomerServiceAiEmployeeService
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public async Task<bool> IsEnabledForNetworkAsync(int selectedOrCompanyNetworkId, CancellationToken ct = default)
    {
        NetworkCustomerServiceSettings? settings = await LoadCompanySettingsAsync(selectedOrCompanyNetworkId, ct);
        if (settings is not { AiEmployeeEnabled: true })
        {
            return false;
        }

        return !string.IsNullOrWhiteSpace(ResolveApiKey(settings));
    }

    public async Task<CustomerServiceActionResult> HandleCustomerTurnAsync(
        int networkId,
        int conversationId,
        string customerMessage,
        string actorUserId,
        bool sendToExternalChannel,
        CancellationToken ct = default,
        int? forcedAgentId = null,
        string? contextAddon = null,
        bool deskMode = false,
        bool suppressRefer = false,
        bool staffFacingSummary = false)
    {
        if (string.IsNullOrWhiteSpace(customerMessage))
        {
            return new CustomerServiceActionResult { Ok = false, Message = "رسالة فارغة" };
        }

        List<int> networkScope = await PricingChargeHelper.GetCompanyScopeNetworkIdsForSelectedAsync(db, networkId, ct);
        CustomerServiceConversation? conv = await db.CustomerServiceConversations
            .Include(c => c.Client)!.ThenInclude(c => c!.Profile)
            .FirstOrDefaultAsync(c => c.Id == conversationId && networkScope.Contains(c.NetworkId), ct);
        if (conv == null)
        {
            return new CustomerServiceActionResult { Ok = false, Message = "المحادثة غير موجودة" };
        }

        if (conv.Status == CustomerServiceConversationStatus.Closed)
        {
            return new CustomerServiceActionResult { Ok = false, Message = "المحادثة مغلقة" };
        }

        if (!deskMode && conv.Status == CustomerServiceConversationStatus.WaitingHuman)
        {
            return new CustomerServiceActionResult
            {
                Ok = true,
                Message = "بانتظار موظف بشري — موظف AI متوقف",
                ConversationId = conv.Id
            };
        }

        NetworkCustomerServiceSettings settings = await GetOrCreateCompanySettingsAsync(networkId, ct);
        if (!settings.AiEmployeeEnabled)
        {
            return new CustomerServiceActionResult { Ok = false, Message = "موظف AI غير مفعّل" };
        }

        string? apiKey = ResolveApiKey(settings);
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            string missingKeyMsg = "لم يُضبط مفتاح Gemini/API لموظف AI. أضفه من إعدادات فريق AI أو إعدادات السيرفر.";
            if (deskMode)
            {
                NetworkCustomerServiceAiAgent? missingAgent = null;
                if (forcedAgentId.HasValue)
                {
                    int companyForMsg = await ResolveCompanyNetworkIdAsync(networkId, ct);
                    missingAgent = await db.NetworkCustomerServiceAiAgents.AsNoTracking()
                        .FirstOrDefaultAsync(a => a.Id == forcedAgentId.Value && a.NetworkId == companyForMsg, ct);
                }

                string label = missingAgent?.DisplayName ?? "موظف AI";
                db.CustomerServiceMessages.Add(new CustomerServiceMessage
                {
                    ConversationId = conv.Id,
                    Author = CustomerServiceMessageAuthor.Assistant,
                    Body = $"[{label}]\n{missingKeyMsg}",
                    SuggestedAction = "config",
                    AiAgentId = missingAgent?.Id,
                    CreatedAtUtc = DateTime.UtcNow
                });
                conv.UpdatedAtUtc = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);
            }

            return new CustomerServiceActionResult
            {
                Ok = false,
                Message = missingKeyMsg,
                ConversationId = conv.Id
            };
        }

        int companyId = await ResolveCompanyNetworkIdAsync(networkId, ct);
        CustomerServiceIntentCategory intent = CustomerServiceIntentRouter.Detect(customerMessage);

        NetworkCustomerServiceAiAgent? agent = null;
        if (forcedAgentId.HasValue)
        {
            agent = await aiTeam.GetEnabledAgentByIdAsync(companyId, forcedAgentId.Value, ct)
                    ?? await db.NetworkCustomerServiceAiAgents.AsNoTracking()
                        .FirstOrDefaultAsync(a => a.Id == forcedAgentId.Value && a.NetworkId == companyId, ct);
        }
        else if (!deskMode && conv.ReferredToAiAgentId.HasValue)
        {
            agent = await aiTeam.GetEnabledAgentByIdAsync(companyId, conv.ReferredToAiAgentId.Value, ct);
        }

        agent ??= forcedAgentId.HasValue
            ? null
            : await aiTeam.ResolveAgentForIntentAsync(companyId, intent, ct);

        if (forcedAgentId.HasValue && agent == null)
        {
            return new CustomerServiceActionResult
            {
                Ok = false,
                Message = "موظف AI المحدد غير موجود",
                ConversationId = conv.Id
            };
        }

        string knowledge = await aiTeam.BuildKnowledgeBlockAsync(companyId, role: agent?.Role, ct: ct);
        if (agent != null)
        {
            string fewShot = CustomerServiceAiTrainingCatalog.BuildFewShotBlock(agent.Role);
            if (!string.IsNullOrWhiteSpace(fewShot))
            {
                knowledge = string.IsNullOrWhiteSpace(knowledge)
                    ? fewShot
                    : knowledge + "\n\n" + fewShot;
            }
        }

        if (!deskMode)
        {
            conv.IntentCategory = intent;
            conv.Priority = CustomerServiceIntentRouter.PriorityFor(intent);
        }

        conv.ActiveAiAgentId = agent?.Id;
        conv.UpdatedAtUtc = DateTime.UtcNow;

        string contextCard = await BuildContextCardAsync(conv, ct);
        if (!string.IsNullOrWhiteSpace(contextAddon))
        {
            contextCard += "\n\nسياق مكتب المدير:\n" + Truncate(contextAddon.Trim(), 3500);
        }

        if (!string.IsNullOrWhiteSpace(conv.AiReferralSummary))
        {
            contextCard += "\n\nإحالة داخلية نشطة من زميل AI:\n" + conv.AiReferralSummary.Trim();
        }
        if (conv.ClientId.HasValue)
        {
            try
            {
                CustomerServiceTransparencyBrief brief = await transparency.BuildBriefAsync(
                    conv.ClientId.Value, companyId, runLiveDiagnosis: false, actorUserId, ct);
                contextCard += "\n\n" + brief.CardArabic;
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "transparency brief for AI context skipped");
            }
        }

        List<(string Role, string Content)> history = await LoadRecentHistoryAsync(conv.Id, ct);

        AiDecision decision;
        try
        {
            decision = await CallLlmAsync(
                settings, agent, knowledge, apiKey, contextCard, history, customerMessage.Trim(),
                forStaffCopilot: staffFacingSummary, ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "AI employee LLM call failed for conversation {Id}", conversationId);
            decision = new AiDecision
            {
                Reply = deskMode
                    ? "تعذّر الرد مؤقتاً من هذا الدور بسبب مشكلة تقنية."
                    : "عذراً، أواجه صعوبة تقنية مؤقتة. سأحوّل طلبك لموظف بشري للمتابعة.",
                Action = deskMode ? "none" : "handoff",
                Reason = "llm_error"
            };
        }

        string replyBody = string.IsNullOrWhiteSpace(decision.Reply)
            ? (deskMode
                ? "لا توجد مساهمة إضافية من هذا الدور حالياً."
                : "شكراً لتواصلك. كيف يمكنني مساعدتك بخصوص اشتراكك؟")
            : Truncate(decision.Reply.Trim(), 3500);

        string displayName = agent?.DisplayName
            ?? (string.IsNullOrWhiteSpace(settings.AiDisplayName) ? "موظف خدمة العملاء" : settings.AiDisplayName.Trim());

        string action = FilterActionByAgent(NormalizeAction(decision.Action), agent);
        if (!staffFacingSummary)
        {
            action = MaybeForceCreatePost(action, agent, customerMessage, decision);
            action = MaybeForcePublishReport(action, agent, customerMessage, decision);
            action = MaybeForcePublishStudyReport(action, agent, customerMessage, decision);
            action = MaybeForceDraftMikroTikScript(action, agent, customerMessage, decision);
            action = MaybeForceReviewMikroTikScript(action, agent, customerMessage, decision);
        }

        if (deskMode && action == "handoff")
        {
            action = "none";
        }

        if ((deskMode && suppressRefer || staffFacingSummary) && action == "refer")
        {
            action = "none";
        }

        // المسودة تخص الإرسال الخارجي فقط — الدردشة داخل التطبيق تظهر للعميل فوراً
        bool holdAsDraft = !deskMode && sendToExternalChannel && ShouldHoldAsDraft(settings);

        if (!deskMode && conv.ClientId.HasValue && (action is "diagnose" or "estimate"))
        {
            try
            {
                replyBody = await EnrichReplyWithTransparencyAsync(
                    conv.ClientId.Value, companyId, actorUserId, action, replyBody, ct);
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "enrich transparency reply skipped");
            }
        }

        string suggested = holdAsDraft && action == "none" ? "draft" : action;

        if (action == "handoff")
        {
            conv.HandoffSummary = BuildHandoffSummary(conv, intent, displayName, decision.Reason, replyBody, contextCard);
        }

        if (deskMode && !string.IsNullOrWhiteSpace(displayName) && !staffFacingSummary)
        {
            string roleLabel = agent != null
                ? CustomerServiceIntentRouter.RoleLabelArabic(agent.Role)
                : "AI";
            replyBody = Truncate($"[{displayName} — {roleLabel}]\n" + replyBody, 3500);
        }
        else if (deskMode && staffFacingSummary)
        {
            replyBody = Truncate("[نتيجة منسّقة للمدير]\n" + replyBody, 3500);
        }

        db.CustomerServiceMessages.Add(new CustomerServiceMessage
        {
            ConversationId = conv.Id,
            Author = CustomerServiceMessageAuthor.Assistant,
            Body = holdAsDraft ? "[مسودة للمراجعة]\n" + replyBody : replyBody,
            SuggestedAction = suggested,
            AiAgentId = agent?.Id,
            CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync(ct);

        await aiTeam.IncrementMetricAsync(companyId, m =>
        {
            m.AiReplies++;
            if (holdAsDraft)
            {
                m.DraftsSaved++;
            }
        }, ct);

        using (IServiceScope actionScope = scopeFactory.CreateScope())
        {
            ICustomerServiceAssistantService assistant =
                actionScope.ServiceProvider.GetRequiredService<ICustomerServiceAssistantService>();

            if (action == "create_ticket" && conv.ClientId.HasValue && !conv.LinkedMaintenanceRequestId.HasValue)
            {
                await assistant.CreateMaintenanceTicketAsync(
                    networkId, conversationId, actorUserId, "فتح تلقائي من موظف AI: " + (decision.Reason ?? ""), ct);
                await aiTeam.IncrementMetricAsync(companyId, m => m.TicketsCreated++, ct);
            }
            else if (action == "create_post")
            {
                try
                {
                    CustomerServiceSocialPost post = await CreateSocialPostFromDecisionAsync(
                        companyId, agent?.Id, conv.Id, decision, ct);
                    replyBody = Truncate(
                        replyBody.Trim()
                        + $"\n\nتم صياغة الإعلان وتجهيز المسودة #{post.Id} (نص+صورة+شعار). راجعها من «منشورات السوشال» ثم انشر يدوياً.",
                        3500);

                    CustomerServiceMessage? lastAi = await db.CustomerServiceMessages
                        .Where(m => m.ConversationId == conv.Id && m.Author == CustomerServiceMessageAuthor.Assistant)
                        .OrderByDescending(m => m.Id)
                        .FirstOrDefaultAsync(ct);
                    if (lastAi != null)
                    {
                        lastAi.Body = holdAsDraft ? "[مسودة للمراجعة]\n" + replyBody : replyBody;
                        lastAi.SuggestedAction = "create_post";
                        await db.SaveChangesAsync(ct);
                    }

                    await aiTeam.IncrementMetricAsync(companyId, m => m.DraftsSaved++, ct);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "create_post failed for conversation {ConversationId}", conversationId);
                }
            }
            else if (action == "publish_report")
            {
                try
                {
                    CustomerServiceAiTechnicalReport report = await technicalReports.CreateFromLiveTrafficAsync(
                        new CreateTechnicalReportCommand
                        {
                            NetworkId = companyId,
                            AiAgentId = agent?.Id,
                            ConversationId = conv.Id,
                            Period = ParseReportPeriod(decision.ReportPeriod, customerMessage),
                            TitleOverride = decision.ReportTitle ?? decision.Headline,
                            SummaryOverride = FirstNonEmpty(decision.ReportSummary, decision.Reply)
                        }, ct);

                    replyBody = Truncate(
                        replyBody.Trim()
                        + $"\n\nتم نشر التقرير التقني #{report.Id}: «{report.Title}» ({report.SampleCount:N0} عيّنة)."
                        + "\nافتحه من «التقارير التقنية» في القائمة أو الرابط: /CustomerService/AiTechnicalReport/" + report.Id,
                        3500);

                    CustomerServiceMessage? lastAi = await db.CustomerServiceMessages
                        .Where(m => m.ConversationId == conv.Id && m.Author == CustomerServiceMessageAuthor.Assistant)
                        .OrderByDescending(m => m.Id)
                        .FirstOrDefaultAsync(ct);
                    if (lastAi != null)
                    {
                        lastAi.Body = holdAsDraft ? "[مسودة للمراجعة]\n" + replyBody : replyBody;
                        lastAi.SuggestedAction = "publish_report";
                        await db.SaveChangesAsync(ct);
                    }

                    await aiTeam.IncrementMetricAsync(companyId, m => m.DraftsSaved++, ct);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "publish_report failed for conversation {ConversationId}", conversationId);
                }
            }
            else if (action == "publish_study_report")
            {
                try
                {
                    CustomerServiceAiStudyReport report = await studyReports.CreateFromOperationalDataAsync(
                        new CreateStudyReportCommand
                        {
                            NetworkId = companyId,
                            AiAgentId = agent?.Id,
                            ConversationId = conv.Id,
                            Period = ParseStudyReportPeriod(decision.ReportPeriod, customerMessage),
                            TitleOverride = decision.ReportTitle ?? decision.Headline,
                            SummaryOverride = FirstNonEmpty(decision.ReportSummary, decision.Reply)
                        }, ct);

                    replyBody = Truncate(
                        replyBody.Trim()
                        + $"\n\nتم نشر تقرير الدراسات #{report.Id}: «{report.Title}» ({report.SampleCount:N0} عيّنة تشغيلية)."
                        + "\nافتحه من «تقارير الدراسات» أو: /CustomerService/AiStudyReport/" + report.Id,
                        3500);

                    CustomerServiceMessage? lastAi = await db.CustomerServiceMessages
                        .Where(m => m.ConversationId == conv.Id && m.Author == CustomerServiceMessageAuthor.Assistant)
                        .OrderByDescending(m => m.Id)
                        .FirstOrDefaultAsync(ct);
                    if (lastAi != null)
                    {
                        lastAi.Body = holdAsDraft ? "[مسودة للمراجعة]\n" + replyBody : replyBody;
                        lastAi.SuggestedAction = "publish_study_report";
                        await db.SaveChangesAsync(ct);
                    }

                    await aiTeam.IncrementMetricAsync(companyId, m => m.DraftsSaved++, ct);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "publish_study_report failed for conversation {ConversationId}", conversationId);
                }
            }
            else if (action == "draft_mikrotik_script")
            {
                try
                {
                    replyBody = await ExecuteDraftMikroTikScriptAsync(
                        companyId, agent, conv, decision, customerMessage, replyBody, holdAsDraft, ct);
                    await aiTeam.IncrementMetricAsync(companyId, m => m.DraftsSaved++, ct);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "draft_mikrotik_script failed for conversation {ConversationId}", conversationId);
                    replyBody = Truncate(
                        replyBody.Trim() + "\n\nتعذّر حفظ مسودة السكربت: " + Truncate(ex.Message, 400),
                        3500);
                    CustomerServiceMessage? lastAi = await db.CustomerServiceMessages
                        .Where(m => m.ConversationId == conv.Id && m.Author == CustomerServiceMessageAuthor.Assistant)
                        .OrderByDescending(m => m.Id)
                        .FirstOrDefaultAsync(ct);
                    if (lastAi != null)
                    {
                        lastAi.Body = holdAsDraft ? "[مسودة للمراجعة]\n" + replyBody : replyBody;
                        await db.SaveChangesAsync(ct);
                    }
                }
            }
            else if (action == "review_mikrotik_script")
            {
                try
                {
                    replyBody = await ExecuteReviewMikroTikScriptAsync(
                        companyId, agent, conv, decision, replyBody, holdAsDraft, ct);
                    await aiTeam.IncrementMetricAsync(companyId, m => m.DraftsSaved++, ct);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "review_mikrotik_script failed for conversation {ConversationId}", conversationId);
                    replyBody = Truncate(
                        replyBody.Trim() + "\n\nتعذّر تسجيل المراجعة: " + Truncate(ex.Message, 400),
                        3500);
                    CustomerServiceMessage? lastAi = await db.CustomerServiceMessages
                        .Where(m => m.ConversationId == conv.Id && m.Author == CustomerServiceMessageAuthor.Assistant)
                        .OrderByDescending(m => m.Id)
                        .FirstOrDefaultAsync(ct);
                    if (lastAi != null)
                    {
                        lastAi.Body = holdAsDraft ? "[مسودة للمراجعة]\n" + replyBody : replyBody;
                        await db.SaveChangesAsync(ct);
                    }
                }
            }
            else if (action == "refer" && !deskMode)
            {
                try
                {
                    await ExecuteReferAsync(companyId, conv, agent, decision, displayName, ct);
                    await aiTeam.IncrementMetricAsync(companyId, m => m.Referrals++, ct);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "refer failed for conversation {ConversationId}", conversationId);
                }
            }
            else if (action == "handoff" && !deskMode)
            {
                conv.ReferredToAiAgentId = null;
                conv.AiReferralSummary = null;
                await db.SaveChangesAsync(ct);
                await assistant.HandoffToHumanAsync(
                    networkId, conversationId, actorUserId, conv.HandoffSummary ?? decision.Reason ?? "طلب تحويل من موظف AI", ct);
                await aiTeam.IncrementMetricAsync(companyId, m => m.Handoffs++, ct);
            }

            if (!deskMode && sendToExternalChannel && settings.AiAutoReplyOnChannels && !holdAsDraft)
            {
                await TrySendExternalAsync(conv, settings, replyBody, ct);
            }
            else if (holdAsDraft && sendToExternalChannel)
            {
                db.CustomerServiceMessages.Add(new CustomerServiceMessage
                {
                    ConversationId = conv.Id,
                    Author = CustomerServiceMessageAuthor.System,
                    Body = "رد AI محفوظ كمسودة (داخل الدوام / سياسة خارج الدوام) — راجع وأرسل يدوياً عند الحاجة.",
                    CreatedAtUtc = DateTime.UtcNow
                });
                await db.SaveChangesAsync(ct);
            }

            return new CustomerServiceActionResult
            {
                Ok = true,
                Message = holdAsDraft ? $"مسودة من {displayName}" : $"رد {displayName}",
                ConversationId = conv.Id,
                Detail = await assistant.GetConversationAsync(networkId, conversationId, ct)
            };
        }
    }

}
