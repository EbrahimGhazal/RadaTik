using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RadaTik.Models;

namespace RadaTik.Services.CustomerService;

public sealed class CustomerServiceAiReplyDraftingService(
    IHttpClientFactory httpClientFactory,
    IOptions<CustomerServiceAiOptions> globalOptions,
    ILogger<CustomerServiceAiReplyDraftingService> logger)
    : ICustomerServiceAiReplyDraftingService
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public async Task<CustomerServiceAiDecision> DraftAsync(
        NetworkCustomerServiceSettings settings,
        NetworkCustomerServiceAiAgent? agent,
        string knowledgeBlock,
        string apiKey,
        string contextCard,
        IReadOnlyList<(string Role, string Content)> history,
        string customerMessage,
        bool forStaffCopilot,
        CancellationToken ct = default)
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

        return ParseDecision(content);
    }

    /// <summary>
    /// Gemini غالباً يلفّ JSON داخل ```json … ```؛ Deserialize المباشر يرمي JsonException فيُعامل كرد تقني فاشل.
    /// </summary>
    public CustomerServiceAiDecision ParseDecision(string content)
    {
        string trimmed = StripMarkdownFence(content.Trim());

        if (TryDeserializeDecision(trimmed, out CustomerServiceAiDecision? direct) && HasReply(direct))
        {
            return direct!;
        }

        int start = trimmed.IndexOf('{');
        int end = trimmed.LastIndexOf('}');
        if (start >= 0 && end > start
            && TryDeserializeDecision(trimmed[start..(end + 1)], out CustomerServiceAiDecision? embedded)
            && HasReply(embedded))
        {
            return embedded!;
        }

        return new CustomerServiceAiDecision { Reply = content.Trim(), Action = "none" };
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

    private static bool TryDeserializeDecision(string json, out CustomerServiceAiDecision? decision)
    {
        try
        {
            decision = JsonSerializer.Deserialize<CustomerServiceAiDecision>(json, JsonOpts);
            return decision != null;
        }
        catch (JsonException)
        {
            decision = null;
            return false;
        }
    }

    private static bool HasReply(CustomerServiceAiDecision? decision) =>
        decision != null && !string.IsNullOrWhiteSpace(decision.Reply);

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

        return fallback.Contains("gemini", StringComparison.OrdinalIgnoreCase) ? fallback : geminiDefault;
    }

    private static string DigitsOnly(string? s)
    {
        if (string.IsNullOrWhiteSpace(s))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(s.Length);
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
