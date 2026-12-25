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
    private async Task<CustomerServiceSocialPost> CreateSocialPostFromDecisionAsync(
        int companyId,
        int? aiAgentId,
        int conversationId,
        AiDecision decision,
        CancellationToken ct)
    {
        string caption = FirstNonEmpty(decision.Caption, decision.Reply, decision.Headline) ?? "منشور جديد";
        string headline = FirstNonEmpty(decision.Headline, Truncate(caption, 80)) ?? "منشور جديد";
        string topic = FirstNonEmpty(decision.Headline, decision.Caption, decision.Reply) ?? "منشور جديد";

        return await socialPosts.CreateDraftAsync(new CreateSocialPostCommand
        {
            NetworkId = companyId,
            AiAgentId = aiAgentId,
            ConversationId = conversationId,
            Topic = topic,
            Detail = decision.Detail,
            Headline = headline,
            Caption = caption,
            Hashtags = decision.Hashtags,
            Subheadline = decision.Hashtags,
            Kind = ParseKind(decision.Kind, topic, decision.Detail),
            Platform = ParsePlatform(decision.Platform),
            Format = ParseFormat(decision.Format),
            Theme = ParseTheme(decision.Theme)
        }, ct);
    }

    private static SocialPostKind ParseKind(string? value, string? topic, string? detail)
    {
        string v = (value ?? "").Trim().ToLowerInvariant();
        return v switch
        {
            "payment" or "paymentdue" or "due" or "تسديد" or "تجديد" => SocialPostKind.PaymentDue,
            "greeting" or "occasion" or "تهنئة" or "عيد" => SocialPostKind.Greeting,
            "offer" or "promo" or "discount" or "عرض" or "تخفيض" => SocialPostKind.Offer,
            "general" or "عام" => SocialPostKind.General,
            _ => CustomerServiceSocialPostService.InferKind(topic, detail)
        };
    }

    private static string? FirstNonEmpty(params string?[] values)
    {
        foreach (string? v in values)
        {
            if (!string.IsNullOrWhiteSpace(v))
            {
                return v.Trim();
            }
        }

        return null;
    }

    private static SocialPostPlatform ParsePlatform(string? value) =>
        (value ?? "").Trim().ToLowerInvariant() switch
        {
            "facebook" or "fb" or "فيسبوك" or "فيس" => SocialPostPlatform.Facebook,
            "instagram" or "ig" or "انستغرام" or "انستقرام" => SocialPostPlatform.Instagram,
            "tiktok" or "تيك" or "تيكتوك" => SocialPostPlatform.TikTok,
            "whatsapp" or "wa" or "واتساب" or "واتس" or "واتس اب" or "واتسآب" => SocialPostPlatform.WhatsApp,
            _ => SocialPostPlatform.General
        };

    private static SocialPostFormat ParseFormat(string? value) =>
        (value ?? "").Trim().ToLowerInvariant() switch
        {
            "story" or "reel" or "storyreel" or "status" or "حالة" or "ستوري" or "ستاتس" => SocialPostFormat.StoryReel,
            "og" or "cover" or "landscape" => SocialPostFormat.Og,
            _ => SocialPostFormat.Square1080
        };

    private static bool AgentCanCreateSocialPost(NetworkCustomerServiceAiAgent? agent) =>
        agent != null
        && (agent.AllowedActions.HasFlag(CustomerServiceAiAllowedActions.CreateSocialPost)
            || agent.Role is CustomerServiceAiAgentRole.SocialMedia or CustomerServiceAiAgentRole.Advertising);

    private static bool LooksLikeCreatePostRequest(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return false;
        }

        string m = message.Trim().ToLowerInvariant();
        string[] keys =
        [
            "منشور", "بوست", "post", "ستوري", "story", "ريل", "reel",
            "حالة واتس", "حالة واتساب", "ستاتس", "status",
            "صورة مع", "شعار", "لوجو", "logo", "جاهز للنشر", "صمّم", "صمم",
            "تصميم منشور", "اعلان بصري", "إعلان بصري", "محتوى جاهز",
            "فكرة اعلان", "فكرة إعلان", "اكتب اعلان", "اكتب إعلان", "صغ اعلان", "صغ إعلان",
            "جهّز اعلان", "جهز اعلان", "جهّز إعلان", "اعلان عن", "إعلان عن"
        ];
        foreach (string k in keys)
        {
            if (m.Contains(k, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static string InferPlatformToken(string message)
    {
        string m = (message ?? "").ToLowerInvariant();
        if (m.Contains("واتس", StringComparison.Ordinal) || m.Contains("whatsapp", StringComparison.Ordinal))
        {
            return "whatsapp";
        }

        if (m.Contains("انستغ", StringComparison.Ordinal) || m.Contains("انستق", StringComparison.Ordinal)
            || m.Contains("instagram", StringComparison.Ordinal))
        {
            return "instagram";
        }

        if (m.Contains("تيك", StringComparison.Ordinal) || m.Contains("tiktok", StringComparison.Ordinal))
        {
            return "tiktok";
        }

        if (m.Contains("فيس", StringComparison.Ordinal) || m.Contains("facebook", StringComparison.Ordinal))
        {
            return "facebook";
        }

        return "general";
    }

    private static string InferFormatToken(string message, string platformToken)
    {
        string m = (message ?? "").ToLowerInvariant();
        if (m.Contains("حالة", StringComparison.Ordinal) || m.Contains("ستوري", StringComparison.Ordinal)
            || m.Contains("story", StringComparison.Ordinal) || m.Contains("status", StringComparison.Ordinal)
            || m.Contains("ستاتس", StringComparison.Ordinal) || m.Contains("ريل", StringComparison.Ordinal))
        {
            return "story";
        }

        if (platformToken == "whatsapp" && (m.Contains("حالة", StringComparison.Ordinal) || m.Contains("status", StringComparison.Ordinal)))
        {
            return "story";
        }

        return "square";
    }

    private static string MaybeForcePublishReport(
        string action,
        NetworkCustomerServiceAiAgent? agent,
        string customerMessage,
        AiDecision decision)
    {
        if (action is "publish_report" or "publish_study_report" or "create_post" or "handoff" or "refer" or "create_ticket"
            or "draft_mikrotik_script" or "review_mikrotik_script")
        {
            return action;
        }

        if (!AgentCanPublishTechnicalReport(agent) || !LooksLikeTechnicalReportRequest(customerMessage))
        {
            return action;
        }

        decision.ReportPeriod ??= InferReportPeriodToken(customerMessage);
        if (string.IsNullOrWhiteSpace(decision.ReportTitle))
        {
            decision.ReportTitle = Truncate(
                FirstNonEmpty(decision.Headline, decision.Reply, "تقرير ترافك") ?? "تقرير ترافك",
                120);
        }

        return "publish_report";
    }

    private static string MaybeForcePublishStudyReport(
        string action,
        NetworkCustomerServiceAiAgent? agent,
        string customerMessage,
        AiDecision decision)
    {
        if (action is "publish_study_report" or "publish_report" or "create_post" or "handoff" or "refer" or "create_ticket"
            or "draft_mikrotik_script" or "review_mikrotik_script")
        {
            return action;
        }

        if (!AgentCanPublishStudyReport(agent) || !LooksLikeStudyReportRequest(customerMessage))
        {
            return action;
        }

        decision.ReportPeriod ??= InferStudyPeriodToken(customerMessage);
        if (string.IsNullOrWhiteSpace(decision.ReportTitle))
        {
            decision.ReportTitle = Truncate(
                FirstNonEmpty(decision.Headline, decision.Reply, "تقرير دراسات") ?? "تقرير دراسات",
                120);
        }

        return "publish_study_report";
    }

    private static string MaybeForceDraftMikroTikScript(
        string action,
        NetworkCustomerServiceAiAgent? agent,
        string customerMessage,
        AiDecision decision)
    {
        if (action is "draft_mikrotik_script" or "review_mikrotik_script" or "publish_report"
            or "publish_study_report" or "create_post" or "handoff" or "refer" or "create_ticket")
        {
            return action;
        }

        if (!AgentCanDraftMikroTik(agent) || !LooksLikeMikroTikScriptRequest(customerMessage))
        {
            return action;
        }

        byte? ros = ParseRouterOsMajor(decision.RouterOsVersion, customerMessage);
        string board = FirstNonEmpty(decision.BoardModel, ExtractBoardModelHint(customerMessage)) ?? "";
        MikroTikScriptFieldGateResult gate = ValidateMikroTikIntake(
            board, ros, FirstNonEmpty(decision.Detail, customerMessage));
        if (!gate.IsComplete)
        {
            decision.Reply = string.IsNullOrWhiteSpace(decision.Reply)
                ? gate.MissingHintArabic
                : decision.Reply;
            return "none";
        }

        decision.BoardModel ??= board;
        decision.RouterOsVersion ??= ros;
        if (string.IsNullOrWhiteSpace(decision.Script))
        {
            return action;
        }

        return "draft_mikrotik_script";
    }

    private static string MaybeForceReviewMikroTikScript(
        string action,
        NetworkCustomerServiceAiAgent? agent,
        string customerMessage,
        AiDecision decision)
    {
        if (action is "review_mikrotik_script" or "draft_mikrotik_script" or "publish_report"
            or "publish_study_report" or "create_post" or "handoff" or "refer" or "create_ticket")
        {
            return action;
        }

        if (!AgentCanReviewMikroTik(agent) || !LooksLikeMikroTikReviewRequest(customerMessage))
        {
            return action;
        }

        decision.Verdict ??= "needs_changes";
        return "review_mikrotik_script";
    }

    private static bool AgentCanDraftMikroTik(NetworkCustomerServiceAiAgent? agent) =>
        agent != null
        && (agent.AllowedActions.HasFlag(CustomerServiceAiAllowedActions.DraftMikroTikScript)
            || agent.Role == CustomerServiceAiAgentRole.MikroTikScriptLead);

    private static bool AgentCanReviewMikroTik(NetworkCustomerServiceAiAgent? agent) =>
        agent != null
        && (agent.AllowedActions.HasFlag(CustomerServiceAiAllowedActions.ReviewMikroTikScript)
            || agent.Role == CustomerServiceAiAgentRole.MikroTikScriptReviewer);

    private static MikroTikScriptFieldGateResult ValidateMikroTikIntake(
        string? boardModel,
        byte? routerOsMajor,
        string? requestDetail)
    {
        if (string.IsNullOrWhiteSpace(boardModel) || boardModel.Trim().Length < 3)
        {
            return new MikroTikScriptFieldGateResult
            {
                IsComplete = false,
                MissingHintArabic = "حدّد موديل اللوحة بدقة (مثال: RB4011iGS+RM أو CCR2004-16G-2S+)."
            };
        }

        if (routerOsMajor is not (6 or 7))
        {
            return new MikroTikScriptFieldGateResult
            {
                IsComplete = false,
                MissingHintArabic = "حدّد إصدار RouterOS الرئيسي: 6 أو 7 فقط."
            };
        }

        if (string.IsNullOrWhiteSpace(requestDetail)
            || requestDetail.Trim().Length < ICustomerServiceMikroTikScriptService.MinRequestDetailLength)
        {
            return new MikroTikScriptFieldGateResult
            {
                IsComplete = false,
                MissingHintArabic =
                    $"اكتب تفاصيل الطلب (≥ {ICustomerServiceMikroTikScriptService.MinRequestDetailLength} حرفاً و≤ {ICustomerServiceMikroTikScriptService.MaxRequestDetailWords} كلمة): الهدف، الواجهات، العناوين/VLAN، وما يجب عدم لمسه."
            };
        }

        int words = CustomerServiceMikroTikScriptService.CountWords(requestDetail);
        if (words > ICustomerServiceMikroTikScriptService.MaxRequestDetailWords)
        {
            return new MikroTikScriptFieldGateResult
            {
                IsComplete = false,
                MissingHintArabic =
                    $"تفاصيل الطلب تجاوزت الحد: {words} كلمة (الحد الأقصى {ICustomerServiceMikroTikScriptService.MaxRequestDetailWords} كلمة)."
            };
        }

        return new MikroTikScriptFieldGateResult { IsComplete = true };
    }

    private static bool LooksLikeMikroTikScriptRequest(string message)
    {
        string m = (message ?? string.Empty).Trim().ToLowerInvariant();
        if (m.Length < 4)
        {
            return false;
        }

        return ContainsAny(m,
            "سكربت", "script", "routeros", "router os", "winbox", "firewall", "mangle",
            "queue", "hotspot", "pppoe", "bridge", "wireguard", "vlan", "nat ",
            "mikrotik", "ميكروتيك", "راوتر بورد", "routerboard", "حلول تقنية");
    }

    private static bool LooksLikeMikroTikReviewRequest(string message)
    {
        string m = (message ?? string.Empty).Trim().ToLowerInvariant();
        return ContainsAny(m,
            "راجع السكربت", "مراجعة سكربت", "اعتماد السكربت", "review script",
            "needs_changes", "approved", "وافق على السكربت", "ارفض السكربت");
    }

    private static byte? ParseRouterOsMajor(object? value, string? fallbackMessage)
    {
        if (value is JsonElement je)
        {
            if (je.ValueKind == JsonValueKind.Number && je.TryGetByte(out byte n))
            {
                return n is 6 or 7 ? n : null;
            }

            if (je.ValueKind == JsonValueKind.String)
            {
                value = je.GetString();
            }
        }

        string s = (value?.ToString() ?? fallbackMessage ?? "").Trim().ToLowerInvariant();
        if (s.Contains('7') && !s.Contains("v6") && !s.Contains("ros6") && !ContainsAny(s, "اصدار 6", "إصدار 6"))
        {
            // prefer explicit 6 if present
        }

        if (ContainsAny(s, "routeros 6", "ros 6", "ros6", "v6", "اصدار 6", "إصدار 6", "version 6"))
        {
            return 6;
        }

        if (ContainsAny(s, "routeros 7", "ros 7", "ros7", "v7", "اصدار 7", "إصدار 7", "version 7"))
        {
            return 7;
        }

        if (byte.TryParse(DigitsOnly(s).Length > 0 ? DigitsOnly(s)[..1] : "", out byte b) && b is 6 or 7)
        {
            return b;
        }

        return null;
    }

    private static string? ExtractBoardModelHint(string message)
    {
        // أنماط شائعة: RB4011, CCR2004, CRS326, hAP, cAP
        System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(
            message ?? "",
            @"\b((?:RB|CCR|CRS|CSS|CAP|hAP|L009|Chateau)[A-Za-z0-9+\-/]*)\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : null;
    }

    private async Task<string> ExecuteDraftMikroTikScriptAsync(
        int companyId,
        NetworkCustomerServiceAiAgent? agent,
        CustomerServiceConversation conv,
        AiDecision decision,
        string customerMessage,
        string replyBody,
        bool holdAsDraft,
        CancellationToken ct)
    {
        byte? ros = ParseRouterOsMajor(decision.RouterOsVersion, customerMessage);
        string board = FirstNonEmpty(decision.BoardModel, ExtractBoardModelHint(customerMessage)) ?? "";
        string detail = FirstNonEmpty(decision.Detail, customerMessage) ?? "";
        MikroTikScriptFieldGateResult gate = ValidateMikroTikIntake(board, ros, detail);
        if (!gate.IsComplete)
        {
            string ask = gate.MissingHintArabic ?? "أكمل حقول الطلب أولاً.";
            string body = Truncate(replyBody.Trim() + "\n\n" + ask, 3500);
            await PatchLastAssistantMessageAsync(conv.Id, body, "none", holdAsDraft, ct);
            return body;
        }

        if (string.IsNullOrWhiteSpace(decision.Script) || decision.Script.Trim().Length < 20)
        {
            string ask = "لم يُرفق نص سكربت كافٍ — أعد الصياغة مع أوامر RouterOS كاملة.";
            string body = Truncate(replyBody.Trim() + "\n\n" + ask, 3500);
            await PatchLastAssistantMessageAsync(conv.Id, body, "none", holdAsDraft, ct);
            return body;
        }

        CustomerServiceMikroTikScriptDraft draft = await mikroTikScripts.SaveLeadDraftAsync(
            new SaveMikroTikLeadDraftCommand
            {
                NetworkId = companyId,
                ConversationId = conv.Id,
                AiAgentId = agent?.Id,
                BoardModel = board,
                RouterOsMajor = ros!.Value,
                RequestTitle = FirstNonEmpty(decision.Headline, decision.ReportTitle, $"سكربت {board}") ?? $"سكربت {board}",
                RequestDetail = detail,
                Assumptions = decision.Assumptions,
                ScriptBody = decision.Script!,
                ExtraWarnings = decision.Warnings
            }, ct);

        string suffix =
            $"\n\nتم حفظ مسودة سكربت MikroTik #{draft.Id} بحالة «قيد المراجعة»."
            + "\nتحذير ثابت: لا يُنفَّذ على الجهاز تلقائياً — راجع ثم الصق يدوياً في Winbox."
            + (string.IsNullOrWhiteSpace(draft.Warnings) ? "" : "\n" + Truncate(draft.Warnings!, 800))
            + "\nالتفاصيل: /CustomerService/AiMikroTikScript/" + draft.Id
            + "\nالخطوة التالية: مراجعة وسام AI ثم إقرار المدير قبل النسخ.";

        string updated = Truncate(replyBody.Trim() + suffix, 3500);
        await PatchLastAssistantMessageAsync(conv.Id, updated, "draft_mikrotik_script", holdAsDraft, ct);
        return updated;
    }

    private async Task<string> ExecuteReviewMikroTikScriptAsync(
        int companyId,
        NetworkCustomerServiceAiAgent? agent,
        CustomerServiceConversation conv,
        AiDecision decision,
        string replyBody,
        bool holdAsDraft,
        CancellationToken ct)
    {
        CustomerServiceMikroTikScriptDraft? open =
            await mikroTikScripts.FindOpenDraftForConversationAsync(companyId, conv.Id, ct);
        if (open == null)
        {
            IReadOnlyList<CustomerServiceMikroTikScriptDraft> recent =
                await mikroTikScripts.ListAsync(companyId, 5, ct);
            open = recent.FirstOrDefault(d =>
                d.Status is MikroTikScriptDraftStatus.UnderReview or MikroTikScriptDraftStatus.NeedsChanges
                    or MikroTikScriptDraftStatus.Draft);
        }

        if (open == null)
        {
            string ask = "لا توجد مسودة سكربت مفتوحة للمراجعة في هذه المحادثة.";
            string body = Truncate(replyBody.Trim() + "\n\n" + ask, 3500);
            await PatchLastAssistantMessageAsync(conv.Id, body, "none", holdAsDraft, ct);
            return body;
        }

        CustomerServiceMikroTikScriptDraft reviewed = await mikroTikScripts.ApplyReviewAsync(
            new ReviewMikroTikScriptCommand
            {
                NetworkId = companyId,
                DraftId = open.Id,
                AiAgentId = agent?.Id,
                Verdict = decision.Verdict ?? "needs_changes",
                ReviewNotes = FirstNonEmpty(decision.ReviewNotes, decision.Reason, decision.Reply)
            }, ct);

        string verdictLabel = reviewed.Status == MikroTikScriptDraftStatus.NeedsChanges
            ? "يحتاج تعديلات"
            : "معتمد من المراجع — بانتظار إقرار المدير";

        string suffix =
            $"\n\nمراجعة المسودة #{reviewed.Id}: {verdictLabel}."
            + "\nلا يُنفَّذ على الجهاز تلقائياً. النسخ بعد إقرار المدير من صفحة التفاصيل."
            + "\n/CustomerService/AiMikroTikScript/" + reviewed.Id;

        string updated = Truncate(replyBody.Trim() + suffix, 3500);
        await PatchLastAssistantMessageAsync(conv.Id, updated, "review_mikrotik_script", holdAsDraft, ct);
        return updated;
    }

    private async Task PatchLastAssistantMessageAsync(
        int conversationId,
        string body,
        string suggestedAction,
        bool holdAsDraft,
        CancellationToken ct)
    {
        CustomerServiceMessage? lastAi = await db.CustomerServiceMessages
            .Where(m => m.ConversationId == conversationId && m.Author == CustomerServiceMessageAuthor.Assistant)
            .OrderByDescending(m => m.Id)
            .FirstOrDefaultAsync(ct);
        if (lastAi == null)
        {
            return;
        }

        lastAi.Body = holdAsDraft ? "[مسودة للمراجعة]\n" + body : body;
        lastAi.SuggestedAction = suggestedAction;
        await db.SaveChangesAsync(ct);
    }

}
