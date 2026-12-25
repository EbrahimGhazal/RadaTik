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

public sealed partial class CustomerServiceAiEmployeeService
{
    private async Task<AiDecision> CallLlmAsync(
        NetworkCustomerServiceSettings settings,
        NetworkCustomerServiceAiAgent? agent,
        string knowledgeBlock,
        string apiKey,
        string contextCard,
        IReadOnlyList<(string Role, string Content)> history,
        string customerMessage,
        bool forStaffCopilot,
        CancellationToken ct)
    {
        CustomerServiceAiOptions global = globalOptions.Value;
        string baseUrl = (settings.AiApiBaseUrl ?? global.BaseUrl
            ?? "https://generativelanguage.googleapis.com/v1beta/openai").TrimEnd('/');
        string model = ResolveLlmModel(settings, global, baseUrl);
        string displayName = agent?.DisplayName
            ?? (string.IsNullOrWhiteSpace(settings.AiDisplayName) ? "موظف خدمة العملاء" : settings.AiDisplayName.Trim());
        AiEmployeeGender gender = agent?.Gender ?? settings.AiGender;
        bool female = gender != AiEmployeeGender.Male;
        string genderLine = female
            ? "شخصيتك أنثى؛ تكلّمي بصيغة المؤنث المهذّبة (أنا جاهزة، سأساعدك، تم فتح الطلب…)."
            : "شخصيتك ذكر؛ تكلّم بصيغة المذكر المهذّبة (أنا جاهز، سأساعدك، تم فتح الطلب…).";
        string waFrom = DigitsOnly(settings.AiWhatsAppFromNumber);
        string channelHint = waFrom.Length > 0
            ? "رقم واتساب الشركة المعتمد للتواصل: " + waFrom + ".\n"
            : "";

        CustomerServiceAiAgentRole agentRole = agent?.Role ?? CustomerServiceAiAgentRole.Reception;
        string rolePrompt = string.IsNullOrWhiteSpace(agent?.SystemPromptOverride)
            ? CustomerServiceIntentRouter.DefaultRolePrompt(agentRole)
            : agent!.SystemPromptOverride!.Trim();

        bool canCreatePost = agent?.AllowedActions.HasFlag(CustomerServiceAiAllowedActions.CreateSocialPost) == true
            || agentRole is CustomerServiceAiAgentRole.SocialMedia or CustomerServiceAiAgentRole.Advertising;
        bool canPublishReport = agent?.AllowedActions.HasFlag(CustomerServiceAiAllowedActions.PublishTechnicalReport) == true
            || agentRole is CustomerServiceAiAgentRole.TechnicalLead or CustomerServiceAiAgentRole.TechnicalAnalyst;
        bool canPublishStudy = agent?.AllowedActions.HasFlag(CustomerServiceAiAllowedActions.PublishStudyReport) == true
            || agentRole is CustomerServiceAiAgentRole.StudiesLead or CustomerServiceAiAgentRole.StudiesTrainer;
        bool canDraftMikroTik = agent?.AllowedActions.HasFlag(CustomerServiceAiAllowedActions.DraftMikroTikScript) == true
            || agentRole == CustomerServiceAiAgentRole.MikroTikScriptLead;
        bool canReviewMikroTik = agent?.AllowedActions.HasFlag(CustomerServiceAiAllowedActions.ReviewMikroTikScript) == true
            || agentRole == CustomerServiceAiAgentRole.MikroTikScriptReviewer;
        bool canRefer = agent?.AllowedActions.HasFlag(CustomerServiceAiAllowedActions.ReferPeer) == true
            && agentRole != CustomerServiceAiAgentRole.InternalCopilot;

        string referHint = canRefer
            ? "يمكنك action=refer مع refer_role وrefer_summary عند خروج الطلب عن اختصاصك لزميل AI.\n"
            : string.Empty;

        string actionHint;
        if (forStaffCopilot)
        {
            actionHint = "أعد JSON: {\"reply\":\"اقتراح رد جاهز للموظف\",\"action\":\"none\",\"reason\":\"\"}";
        }
        else if (canDraftMikroTik)
        {
            actionHint =
                "أعد JSON فقط بهذا الشكل:\n" +
                "{\"reply\":\"ملخص قصير\",\"action\":\"draft_mikrotik_script|refer|handoff|none\",\"reason\":\"\"," +
                "\"board_model\":\"RB4011iGS+RM\",\"routeros_version\":7,\"script\":\"# تعليقات ثم أوامر\",\"warnings\":\"تحذيرات\",\"assumptions\":\"افتراضات\"}\n" +
                "بوابة إلزامية: لا draft_mikrotik_script بلا موديل دقيق + ROS 6|7 + تفاصيل ≥40 حرفاً — اسأل الناقص بدل الاختلاق.\n" +
                "السكربت للنسخ اليدوي في Winbox Terminal فقط — ممنوع أي تنفيذ/API على الجهاز.\n" +
                "ترويسة تعليقات: الموديل، ROS، الهدف، تاريخ، تحذير إنتاج. أوامر مرتبة ثم /print للقراءة فقط عند الحاجة.\n" +
                "لا تخلط أوامر v6/v7. بعد المسودة صعّد لـ MikroTikScriptReviewer.\n" +
                referHint;
        }
        else if (canReviewMikroTik)
        {
            actionHint =
                "أعد JSON فقط بهذا الشكل:\n" +
                "{\"reply\":\"ملخص المراجعة\",\"action\":\"review_mikrotik_script\",\"reason\":\"\"," +
                "\"verdict\":\"approved|needs_changes\",\"review_notes\":\"قائمة فحص: ROS، واجهات، ترتيب، أثر جانبي\"}\n" +
                "راجع المسودة الحالية في المحادثة. لا تعتمد Critical بلا ذكر صريح. ممنوع Ready بلا مراجعتك + إقرار المدير لاحقاً.\n" +
                "النسخ يدوي فقط — لا تنفيذ على MikroTik من النظام.\n" +
                referHint;
        }
        else if (canPublishStudy)
        {
            actionHint =
                "أعد JSON فقط بهذا الشكل:\n" +
                "{\"reply\":\"نص الرد\",\"action\":\"publish_study_report|refer|handoff|none\",\"reason\":\"\"," +
                "\"report_period\":\"daily|weekly\",\"report_title\":\"عنوان التقرير\",\"report_summary\":\"ملخص عربي موجز\"}\n" +
                "إلزامي: عند طلب تقرير دراسات/أقسام/تدريب AI أو تحليل أداء الأقسام → action=publish_study_report فوراً.\n" +
                "المصدر تشغيلي داخل النظام فقط (محادثات AI، منشورات، تقارير تقنية، سجل تدقيق الشاشات). ممنوع التتبّع خارج التطبيق.\n" +
                "reply جملة قصيرة تؤكد نشر التقرير مع رقمه وتشير لصفحة «تقارير الدراسات».\n" +
                referHint;
        }
        else if (canPublishReport)
        {
            actionHint =
                "أعد JSON فقط بهذا الشكل:\n" +
                "{\"reply\":\"نص الرد\",\"action\":\"publish_report|refer|handoff|none\",\"reason\":\"\"," +
                "\"report_period\":\"daily|weekly|monthly\",\"report_title\":\"عنوان التقرير\",\"report_summary\":\"ملخص عربي موجز\"}\n" +
                "إلزامي: عند أي طلب لتقرير ترافك/أبراج/يومي/أسبوعي/شهري أو اقتراح عتبة برج → action=publish_report فوراً.\n" +
                "النظام يبني المخططات من عيّنات MikroTik الحية وينشر صفحة «التقارير التقنية» — لا تختلق أرقاماً.\n" +
                "reply جملة قصيرة تؤكد أن التقرير نُشر مع رقم التقرير.\n" +
                "ممنوع تطبيق عتبات على الإنتاج أو تغيير إعدادات MikroTik.\n" +
                referHint;
        }
        else if (canCreatePost && agentRole == CustomerServiceAiAgentRole.Advertising)
        {
            actionHint =
                "أعد JSON فقط بهذا الشكل:\n" +
                "{\"reply\":\"نص الرد\",\"action\":\"create_post|refer|handoff\",\"reason\":\"\"," +
                "\"headline\":\"عنوان جذاب قصير\",\"caption\":\"نص الإعلان الكامل الجاهز للنسخ\",\"hashtags\":\"#وسم1 #وسم2\"," +
                "\"kind\":\"general|payment|greeting|offer\",\"detail\":\"موعد أو مناسبة أو تفاصيل العرض\"," +
                "\"platform\":\"whatsapp|facebook|instagram|tiktok|general\",\"format\":\"story|square|og\",\"theme\":\"light|dark\"}\n" +
                "سير العمل الإلزامي: مدير الشركة يعطيك فكرة الإعلان فقط → أنت تصوغ الكلمات كاملة وتفعّل action=create_post فوراً.\n" +
                "حوّل الفكرة إلى headline + caption احترافي بهوية شركة إنترنت (واضح، مقنع، جاهز للنشر).\n" +
                "اختر kind المناسب من الفكرة (payment/greeting/offer/general). لا تكتفِ بنصيحة تسويقية بدون مسودة.\n" +
                "reply جملة قصيرة فقط: أكّد أن المسودة جاهزة للمراجعة في «منشورات السوشال» ثم النشر اليدوي.\n" +
                "ممنوع النشر التلقائي أو تشغيل إعلانات مدفوعة.\n" +
                referHint;
        }
        else if (canCreatePost)
        {
            actionHint =
                "أعد JSON فقط بهذا الشكل:\n" +
                "{\"reply\":\"نص الرد\",\"action\":\"none|create_post|refer|handoff\",\"reason\":\"سبب قصير اختياري\"," +
                "\"refer_role\":\"Faults|Subscriptions|...\",\"refer_summary\":\"ملخص الإحالة للزميل\"," +
                "\"headline\":\"عنوان قصير على الصورة\",\"caption\":\"نص المنشور الكامل\",\"hashtags\":\"#وسم1 #وسم2\"," +
                "\"kind\":\"general|payment|greeting|offer\",\"detail\":\"موعد/مناسبة/تفاصيل العرض\"," +
                "\"platform\":\"general|facebook|instagram|tiktok|whatsapp\",\"format\":\"square|story|og\",\"theme\":\"light|dark\"}\n" +
                "إلزامي: استخدم action=create_post فوراً عند أي طلب لمنشور/بوست/ستوري/حالة واتساب/صورة مع شعار أو أسعار باقات — لا تكتفِ بنصيحة.\n" +
                "kind=payment لتذكير التسديد (سيُدرج النظام أسعار الباقات تلقائياً)، kind=greeting للتهاني، kind=offer للعروض.\n" +
                "حالة واتساب أو ستوري → platform=whatsapp وformat=story. detail = الموعد أو اسم المناسبة أو نص العرض.\n" +
                "املأ headline وcaption (عربي راقٍ). reply جملة قصيرة تؤكد تجهيز المسودة.\n" +
                "لا تنشر فعلياً — مسودة فقط.\n" +
                referHint +
                "استخدم handoff عند غضب أو طلب موظف بشري أو موضوع قانوني.";
        }
        else
        {
            actionHint =
                "أعد JSON فقط بهذا الشكل:\n" +
                "{\"reply\":\"نص الرد للعميل\",\"action\":\"none|diagnose|estimate|create_ticket|refer|handoff\"," +
                "\"reason\":\"سبب قصير اختياري\",\"refer_role\":\"Faults|Subscriptions|...\",\"refer_summary\":\"ملخص الإحالة\"}\n" +
                "استخدم diagnose عند طلب فهم سبب العطل أو الانقطاع.\n" +
                "استخدم estimate عند السؤال عن التكلفة/الأسعار.\n" +
                "استخدم create_ticket عند انقطاع مؤكد أو عطل يحتاج فني وبعد توضيح تقدير تقريبي إن وُجد في البطاقة.\n" +
                referHint +
                "استخدم handoff عند غضب العميل أو طلب صريح لموظف أو موضوع قانوني.\n" +
                "كن شفافاً: اذكر حالة الاشتراك والاتصال والتقدير المالي من البطاقة دون اختلاق أرقام.";
        }

        string audience = forStaffCopilot
            ? "اكتب اقتراحاً للموظف البشري فقط (لا تخاطب العميل كموظف ظاهر)."
            : "تحدث بالعربية الفصحى المبسّطة أو العامية المهذّبة حسب أسلوب العميل.\n" +
              "أسلوب راقٍ وواضح: طمئن العميل، اشرح الخطوة التالية، وزد الشفافية حول التكلفة والسبب المحتمل.\n" +
              "قدّم نفسك باسمك عندما يلزم.";

        string system =
            "أنت «" + displayName + "»، " + CustomerServiceIntentRouter.RoleLabelArabic(agentRole) +
            " لشركة إنترنت تستخدم نظام RadaTik.\n" +
            genderLine + "\n" +
            channelHint +
            rolePrompt + "\n" +
            audience + "\n" +
            "اعتمد فقط على بطاقة الشفافية والحالة والمعرفة المعطاة — لا تختلق بيانات اشتراك أو اتصال أو أسعار.\n" +
            "ممنوع تماماً: قطع الخدمة، تفعيل/تعطيل، خصم مالي، حذف، كشف كلمات مرور، أو تنفيذ تغييرات تقنية حساسة.\n" +
            "إذا لم يُربط مشترك بعد اطلب اسم المستخدم أو رقم الجوال بلطف.\n" +
            actionHint;

        if (!forStaffCopilot && agentRole != CustomerServiceAiAgentRole.InternalCopilot)
        {
            system += "\n\n" + CustomerServiceTeamPlaybook.CollaborationProtocol;
        }

        string dutyHint = CustomerServiceAiDutyRoster.SoftPromptHint(
            CustomerServiceAiDutyRoster.GetCurrentSlot(
                CustomerServiceAiDutyRoster.BuildFromSettings(settings)));
        if (!string.IsNullOrWhiteSpace(dutyHint))
        {
            system += dutyHint;
        }

        if (!string.IsNullOrWhiteSpace(knowledgeBlock))
        {
            system += "\n\n" + knowledgeBlock;
        }

        var messages = new List<object>
        {
            new { role = "system", content = system + "\n\nبطاقة الحالة:\n" + contextCard }
        };
        foreach ((string role, string historyContent) in history.TakeLast(8))
        {
            messages.Add(new { role, content = historyContent });
        }

        messages.Add(new { role = "user", content = customerMessage });

        bool gemini = model.Contains("gemini", StringComparison.OrdinalIgnoreCase)
                      || baseUrl.Contains("generativelanguage.googleapis.com", StringComparison.OrdinalIgnoreCase);

        object payload = gemini
            ? new { model, temperature = 0.4, messages }
            : new { model, temperature = 0.4, response_format = new { type = "json_object" }, messages };

        HttpClient client = httpClientFactory.CreateClient("CustomerServiceAi");
        using var req = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/chat/completions");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        using HttpResponseMessage resp = await client.SendAsync(req, ct);
        string body = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
        {
            logger.LogWarning("LLM HTTP {Status} model={Model} url={Url}: {Body}",
                (int)resp.StatusCode, model, baseUrl, Truncate(body, 500));
            throw new InvalidOperationException($"LLM HTTP {(int)resp.StatusCode} model={model}");
        }

        using JsonDocument doc = JsonDocument.Parse(body);
        string? content = doc.RootElement
            .GetProperty("choices")[0]
            .GetProperty("message")
            .GetProperty("content")
            .GetString();

        if (string.IsNullOrWhiteSpace(content))
        {
            throw new InvalidOperationException("empty LLM content");
        }

        return ParseAiDecision(content);
    }

    /// <summary>
    /// Gemini غالباً يلفّ JSON داخل ```json … ```؛ Deserialize المباشر يرمي JsonException فيُعامل كرد تقني فاشل.
    /// </summary>
    private static AiDecision ParseAiDecision(string content)
    {
        string trimmed = StripMarkdownFence(content.Trim());

        if (TryDeserializeDecision(trimmed, out AiDecision? direct) && HasReply(direct))
        {
            return direct!;
        }

        int start = trimmed.IndexOf('{');
        int end = trimmed.LastIndexOf('}');
        if (start >= 0 && end > start
            && TryDeserializeDecision(trimmed[start..(end + 1)], out AiDecision? embedded)
            && HasReply(embedded))
        {
            return embedded!;
        }

        return new AiDecision { Reply = content.Trim(), Action = "none" };
    }

    private static string StripMarkdownFence(string text)
    {
        if (!text.StartsWith("```", StringComparison.Ordinal))
        {
            return text;
        }

        int firstNl = text.IndexOf('\n');
        string body = firstNl >= 0 ? text[(firstNl + 1)..] : text[3..];
        int fence = body.LastIndexOf("```", StringComparison.Ordinal);
        if (fence >= 0)
        {
            body = body[..fence];
        }

        return body.Trim();
    }

    private static bool TryDeserializeDecision(string json, out AiDecision? decision)
    {
        try
        {
            decision = JsonSerializer.Deserialize<AiDecision>(json, JsonOpts);
            return decision != null;
        }
        catch (JsonException)
        {
            decision = null;
            return false;
        }
    }

    private static bool HasReply(AiDecision? decision) =>
        decision != null && !string.IsNullOrWhiteSpace(decision.Reply);


    private async Task<string> BuildContextCardAsync(CustomerServiceConversation conv, CancellationToken ct)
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

    private async Task<List<(string Role, string Content)>> LoadRecentHistoryAsync(int conversationId, CancellationToken ct)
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
            // آخر رسالة عميل ستُعاد كـ user الحالي — نتخطى التكرار عبر أخذ كل شيء قبل الأخيرة في المستدعي
            history.Add((role, m.Body));
        }

        // أزل آخر رسالة إن كانت نفس رسالة العميل الحالية (أُضيفت للتو)
        if (history.Count > 0 && history[^1].Item1 == "user")
        {
            history.RemoveAt(history.Count - 1);
        }

        return history;
    }

    private string? ResolveApiKey(NetworkCustomerServiceSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.AiApiKey))
        {
            return settings.AiApiKey.Trim();
        }

        if (!string.IsNullOrWhiteSpace(globalOptions.Value.ApiKey))
        {
            return globalOptions.Value.ApiKey.Trim();
        }

        // احتياطي: قراءة مباشرة من البيئة/الإعدادات إن لم تُربَط Options بعد إعادة التشغيل
        string? fromConfig = configuration["CustomerServiceAi:ApiKey"]
                             ?? configuration["CustomerServiceAi__ApiKey"]
                             ?? configuration["GEMINI_API_KEY"];
        return string.IsNullOrWhiteSpace(fromConfig) ? null : fromConfig.Trim();
    }

    /// <summary>
    /// يختار نموذج الدردشة؛ عند مزود Gemini يتجاهل قيم OpenAI القديمة المخزّنة في إعدادات الشبكة (مثل gpt-*).
    /// </summary>
    private static string ResolveLlmModel(
        NetworkCustomerServiceSettings settings,
        CustomerServiceAiOptions global,
        string baseUrl)
    {
        const string geminiDefault = "gemini-3.6-flash";
        string fallback = string.IsNullOrWhiteSpace(global.Model) ? geminiDefault : global.Model.Trim();
        string configured = string.IsNullOrWhiteSpace(settings.AiModel) ? fallback : settings.AiModel.Trim();
        bool geminiEndpoint = baseUrl.Contains("generativelanguage.googleapis.com", StringComparison.OrdinalIgnoreCase);
        if (!geminiEndpoint)
        {
            return configured;
        }

        if (configured.Contains("gemini", StringComparison.OrdinalIgnoreCase))
        {
            return configured;
        }

        // إعداد شبكة قديم (gpt-4o-mini / gpt-40-mini …) مع endpoint جيميني → استخدم النموذج العام
        return fallback.Contains("gemini", StringComparison.OrdinalIgnoreCase) ? fallback : geminiDefault;
    }

    private async Task<NetworkCustomerServiceSettings?> LoadCompanySettingsAsync(int selectedNetworkId, CancellationToken ct)
    {
        int companyId = await ResolveCompanyNetworkIdAsync(selectedNetworkId, ct);
        return await db.NetworkCustomerServiceSettings.AsNoTracking()
            .FirstOrDefaultAsync(s => s.NetworkId == companyId, ct);
    }

    private async Task<NetworkCustomerServiceSettings> GetOrCreateCompanySettingsAsync(int selectedNetworkId, CancellationToken ct)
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

    private static string NormalizeAction(string? action)
    {
        string a = (action ?? "none").Trim().ToLowerInvariant();
        return a switch
        {
            "diagnose" or "diagnosis" or "fault" => "diagnose",
            "estimate" or "pricing" or "price" or "cost" => "estimate",
            "create_ticket" or "ticket" or "maintenance" => "create_ticket",
            "create_post" or "post" or "social_post" or "draft_post" => "create_post",
            "publish_study_report" or "study_report" or "studies_report" or "training_report"
                or "تقرير_دراسات" or "تقرير دراسات" => "publish_study_report",
            "publish_report" or "technical_report" or "traffic_report"
                or "تقرير_ترافك" or "تقرير ترافك" => "publish_report",
            "draft_mikrotik_script" or "mikrotik_script" or "routeros_script" or "draft_script"
                or "سكربت_ميكروتيك" or "سكربت mikrotik" => "draft_mikrotik_script",
            "review_mikrotik_script" or "review_script" or "مراجعة_سكربت" or "مراجعة سكربت"
                => "review_mikrotik_script",
            "refer" or "refer_peer" or "escalate_ai" or "transfer_ai" => "refer",
            "handoff" or "human" or "agent" => "handoff",
            _ => "none"
        };
    }

    private async Task ExecuteReferAsync(
        int companyId,
        CustomerServiceConversation conv,
        NetworkCustomerServiceAiAgent? fromAgent,
        AiDecision decision,
        string fromDisplayName,
        CancellationToken ct)
    {
        CustomerServiceAiAgentRole? targetRole = CustomerServiceIntentRouter.TryParseRole(decision.ReferRole);
        if (targetRole == null || targetRole == CustomerServiceAiAgentRole.InternalCopilot)
        {
            return;
        }

        if (fromAgent != null && targetRole == fromAgent.Role)
        {
            return;
        }

        NetworkCustomerServiceAiAgent? target = await aiTeam.ResolveEnabledAgentByRoleAsync(
            companyId, targetRole.Value, ct);
        if (target == null)
        {
            return;
        }

        string summary = FirstNonEmpty(decision.ReferSummary, decision.Reason, decision.Reply)
                         ?? "إحالة داخلية للمتابعة.";
        string block =
            $"من: {fromDisplayName} ({CustomerServiceIntentRouter.RoleLabelArabic(fromAgent?.Role ?? CustomerServiceAiAgentRole.Reception)})\n" +
            $"إلى: {target.DisplayName} ({CustomerServiceIntentRouter.RoleLabelArabic(target.Role)})\n" +
            "الملخص: " + Truncate(summary.Trim(), 1200);

        conv.ReferredToAiAgentId = target.Id;
        conv.AiReferralSummary = Truncate(block, 2000);
        conv.ActiveAiAgentId = target.Id;
        conv.UpdatedAtUtc = DateTime.UtcNow;

        db.CustomerServiceMessages.Add(new CustomerServiceMessage
        {
            ConversationId = conv.Id,
            Author = CustomerServiceMessageAuthor.System,
            Body = "إحالة داخلية بين موظفي AI:\n" + conv.AiReferralSummary,
            SuggestedAction = "refer",
            AiAgentId = fromAgent?.Id,
            CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync(ct);
    }

}
