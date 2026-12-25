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
    private static bool AgentCanPublishStudyReport(NetworkCustomerServiceAiAgent? agent) =>
        agent != null
        && (agent.AllowedActions.HasFlag(CustomerServiceAiAllowedActions.PublishStudyReport)
            || agent.Role is CustomerServiceAiAgentRole.StudiesLead or CustomerServiceAiAgentRole.StudiesTrainer);

    private static bool LooksLikeStudyReportRequest(string message)
    {
        string m = (message ?? string.Empty).Trim().ToLowerInvariant();
        if (m.Length < 4)
        {
            return false;
        }

        return ContainsAny(m,
            "تقرير دراسات", "تقرير الاقسام", "تقرير الأقسام", "دراسات يومي",
            "تدريب موظفي ai", "تدريب فريق ai", "تحليل اداء", "تحليل أداء",
            "توصيات تدريب", "publish_study_report", "study report", "studies report",
            "مدرب", "قسم الدراسات");
    }

    private static string InferStudyPeriodToken(string message)
    {
        string m = (message ?? string.Empty).Trim().ToLowerInvariant();
        if (ContainsAny(m, "أسبوعي", "اسبوعي", "أسبوع", "اسبوع", "weekly"))
        {
            return "weekly";
        }

        if (ContainsAny(m, "شهري", "شهر", "من أول الشهر", "من اول الشهر", "monthly", "month-to-date", "mtd"))
        {
            return "monthly";
        }

        return "daily";
    }

    private static AiStudyReportPeriod ParseStudyReportPeriod(string? value, string? fallbackMessage)
    {
        string v = (value ?? InferStudyPeriodToken(fallbackMessage ?? "")).Trim().ToLowerInvariant();
        return v switch
        {
            "weekly" or "week" or "أسبوعي" or "اسبوعي" => AiStudyReportPeriod.Weekly,
            "monthly" or "month" or "mtd" or "month_to_date" or "شهر" or "شهري" => AiStudyReportPeriod.Monthly,
            "adhoc" or "ad_hoc" or "حسب الطلب" => AiStudyReportPeriod.AdHoc,
            _ => AiStudyReportPeriod.Daily
        };
    }

    private static bool AgentCanPublishTechnicalReport(NetworkCustomerServiceAiAgent? agent) =>
        agent != null
        && (agent.AllowedActions.HasFlag(CustomerServiceAiAllowedActions.PublishTechnicalReport)
            || agent.Role is CustomerServiceAiAgentRole.TechnicalLead or CustomerServiceAiAgentRole.TechnicalAnalyst);

    private static bool LooksLikeTechnicalReportRequest(string message)
    {
        string m = (message ?? string.Empty).Trim().ToLowerInvariant();
        if (m.Length < 4)
        {
            return false;
        }

        return ContainsAny(m,
            "تقرير ترافك", "تقرير ترافيك", "تقرير يومي", "تقرير أسبوعي", "تقرير اسبوعي",
            "تقرير شهري", "تقرير الأبراج", "تقرير الابراج", "عتبة", "عتبه",
            "traffic report", "daily report", "weekly report", "monthly report",
            "publish_report", "مخطط ترافك", "إحصاء ترافك", "احصاء ترافك",
            "min max", "min/max", "أقل وأكبر", "اقل واكبر");
    }

    private static string InferReportPeriodToken(string message)
    {
        string m = (message ?? string.Empty).Trim().ToLowerInvariant();
        if (ContainsAny(m, "شهري", "شهر", "monthly", "30 يوم", "30 يوم"))
        {
            return "monthly";
        }

        if (ContainsAny(m, "أسبوعي", "اسبوعي", "أسبوع", "اسبوع", "weekly", "7 أيام", "7 ايام"))
        {
            return "weekly";
        }

        return "daily";
    }

    private static AiTechnicalReportPeriod ParseReportPeriod(string? value, string? fallbackMessage)
    {
        string v = (value ?? InferReportPeriodToken(fallbackMessage ?? "")).Trim().ToLowerInvariant();
        return v switch
        {
            "weekly" or "week" or "أسبوعي" or "اسبوعي" => AiTechnicalReportPeriod.Weekly,
            "monthly" or "month" or "شهري" => AiTechnicalReportPeriod.Monthly,
            "adhoc" or "ad_hoc" or "حسب الطلب" => AiTechnicalReportPeriod.AdHoc,
            _ => AiTechnicalReportPeriod.Daily
        };
    }

    private static bool ContainsAny(string haystack, params string[] needles)
    {
        foreach (string n in needles)
        {
            if (haystack.Contains(n, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// إن أعطى المدير فكرة إعلان/منشور ورفض النموذج create_post — نفرضه حتى لا يبقى الرد استشارياً فقط.
    /// </summary>
    private static string MaybeForceCreatePost(
        string action,
        NetworkCustomerServiceAiAgent? agent,
        string customerMessage,
        AiDecision decision)
    {
        if (action is "create_post" or "publish_report" or "publish_study_report" or "handoff" or "refer"
            or "draft_mikrotik_script" or "review_mikrotik_script")
        {
            return action;
        }

        bool advertisingIdea = agent?.Role == CustomerServiceAiAgentRole.Advertising
            && LooksLikeAdvertisingIdea(customerMessage);
        bool visualRequest = LooksLikeCreatePostRequest(customerMessage);

        if (!AgentCanCreateSocialPost(agent) || (!advertisingIdea && !visualRequest))
        {
            return action;
        }

        string platform = string.IsNullOrWhiteSpace(decision.Platform)
            ? InferPlatformToken(customerMessage)
            : decision.Platform!;
        decision.Platform = platform;
        decision.Format = string.IsNullOrWhiteSpace(decision.Format)
            ? InferFormatToken(customerMessage, platform)
            : decision.Format;
        decision.Theme ??= "light";
        decision.Kind ??= InferKindToken(customerMessage);

        if (string.IsNullOrWhiteSpace(decision.Caption))
        {
            // للموظف الإعلاني: الفكرة خام — نمرّرها كموضوع؛ خدمة النسخ تصقل النص لاحقاً
            decision.Caption = FirstNonEmpty(decision.Reply, customerMessage);
        }

        if (string.IsNullOrWhiteSpace(decision.Headline))
        {
            string? source = FirstNonEmpty(decision.Headline, decision.Caption, customerMessage);
            decision.Headline = Truncate(source ?? "إعلان جديد", 80);
        }

        if (string.IsNullOrWhiteSpace(decision.Detail) && advertisingIdea)
        {
            decision.Detail = Truncate(customerMessage.Trim(), 300);
        }

        if (string.IsNullOrWhiteSpace(decision.Reply) || decision.Reply.Length > 400)
        {
            decision.Reply = agent?.Role == CustomerServiceAiAgentRole.Advertising
                ? "تم — صغتُ كلمات الإعلان وجهّزت مسودة بصرية للمراجعة في «منشورات السوشال» ثم النشر اليدوي."
                : "تم — جهّزت لك مسودة بصرية (نص + صورة مع الشعار) للمراجعة قبل النشر اليدوي.";
        }

        decision.Action = "create_post";
        decision.Reason = string.IsNullOrWhiteSpace(decision.Reason)
            ? (advertisingIdea ? "forced_advertising_idea" : "forced_visual_draft")
            : decision.Reason;
        return "create_post";
    }

    /// <summary>فكرة إعلان من المدير لموظف الإعلانات — أي نص جوهري ليس مجرد تحية.</summary>
    private static bool LooksLikeAdvertisingIdea(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return false;
        }

        string m = message.Trim();
        if (m.Length < 8)
        {
            return false;
        }

        string lower = m.ToLowerInvariant();
        string[] greetingsOnly =
        [
            "مرحبا", "مرحباً", "السلام", "أهلا", "اهلا", "شكرا", "شكراً", "تمام", "حسنا", "اوك", "ok", "hi", "hello"
        ];
        if (m.Length < 24)
        {
            foreach (string g in greetingsOnly)
            {
                if (lower == g || lower.StartsWith(g + " ", StringComparison.Ordinal))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static string InferKindToken(string message)
    {
        SocialPostKind kind = CustomerServiceSocialPostService.InferKind(message, null);
        return kind switch
        {
            SocialPostKind.PaymentDue => "payment",
            SocialPostKind.Greeting => "greeting",
            SocialPostKind.Offer => "offer",
            _ => "general"
        };
    }

    private static SocialPostTheme ParseTheme(string? value) =>
        (value ?? "").Trim().ToLowerInvariant() switch
        {
            "dark" or "داكن" => SocialPostTheme.Dark,
            _ => SocialPostTheme.Light
        };

    private async Task<string> EnrichReplyWithTransparencyAsync(
        int clientId,
        int companyNetworkId,
        string actorUserId,
        string action,
        string replyBody,
        CancellationToken ct)
    {
        if (action == "diagnose")
        {
            SubscriberFaultDiagnosisDto? diagnosis = await transparency.TryDiagnoseAsync(
                clientId, companyNetworkId, actorUserId, ct);
            CustomerServiceTransparencyBrief brief = await transparency.BuildBriefAsync(
                clientId, companyNetworkId, runLiveDiagnosis: false, actorUserId, ct);
            string block = diagnosis == null
                ? brief.CardArabic
                : transparency.FormatDiagnosisArabic(diagnosis, brief.SuggestedEstimateSyp)
                  + "\n\n" + brief.CardArabic;
            return Truncate(replyBody.Trim() + "\n\n" + block, 3500);
        }

        CustomerServiceTransparencyBrief prices = await transparency.BuildBriefAsync(
            clientId, companyNetworkId, runLiveDiagnosis: false, actorUserId, ct);
        string estimate = transparency.FormatEstimatesArabic(prices.PriceQuotes, prices.SuggestedMaintenanceLabel);
        if (prices.RenewalPriceWithVat.HasValue)
        {
            estimate += $"\n\nتجديد الباقة ({prices.ProfileName}): {prices.RenewalPriceWithVat.Value:N0} ل.س — رصيدك {prices.WalletBalance:N0} ل.س.";
        }

        return Truncate(replyBody.Trim() + "\n\n" + estimate, 3500);
    }

    private static string FilterActionByAgent(string action, NetworkCustomerServiceAiAgent? agent)
    {
        if (agent == null)
        {
            return action;
        }

        CustomerServiceAiAllowedActions allowed = agent.AllowedActions;
        return action switch
        {
            "create_ticket" when !allowed.HasFlag(CustomerServiceAiAllowedActions.CreateTicket) => "handoff",
            "create_post" when !allowed.HasFlag(CustomerServiceAiAllowedActions.CreateSocialPost) => "none",
            "publish_report" when !allowed.HasFlag(CustomerServiceAiAllowedActions.PublishTechnicalReport)
                && agent.Role is not (CustomerServiceAiAgentRole.TechnicalLead or CustomerServiceAiAgentRole.TechnicalAnalyst)
                => "none",
            "publish_study_report" when !allowed.HasFlag(CustomerServiceAiAllowedActions.PublishStudyReport)
                && agent.Role is not (CustomerServiceAiAgentRole.StudiesLead or CustomerServiceAiAgentRole.StudiesTrainer)
                => "none",
            "draft_mikrotik_script" when !allowed.HasFlag(CustomerServiceAiAllowedActions.DraftMikroTikScript)
                && agent.Role is not CustomerServiceAiAgentRole.MikroTikScriptLead
                => "none",
            "review_mikrotik_script" when !allowed.HasFlag(CustomerServiceAiAllowedActions.ReviewMikroTikScript)
                && agent.Role is not CustomerServiceAiAgentRole.MikroTikScriptReviewer
                => "none",
            "refer" when !allowed.HasFlag(CustomerServiceAiAllowedActions.ReferPeer) => "none",
            "handoff" when !allowed.HasFlag(CustomerServiceAiAllowedActions.Handoff) => "none",
            "diagnose" or "estimate" when !allowed.HasFlag(CustomerServiceAiAllowedActions.Reply) => "none",
            _ => action
        };
    }

    private static bool ShouldHoldAsDraft(NetworkCustomerServiceSettings settings)
    {
        bool inHours = IsWithinBusinessHours(settings);
        if (settings.AiDraftModeEnabled && inHours)
        {
            return true;
        }

        if (settings.AiAfterHoursOnlyAutoReply && inHours)
        {
            return true;
        }

        return false;
    }

    private static bool IsWithinBusinessHours(NetworkCustomerServiceSettings settings)
    {
        int start = Math.Clamp(settings.AiBusinessHoursStartLocal, 0, 23);
        int end = Math.Clamp(settings.AiBusinessHoursEndLocal, 0, 23);
        int hour = DateTime.Now.Hour;
        if (start == end)
        {
            return true;
        }

        if (start < end)
        {
            return hour >= start && hour < end;
        }

        // عبر منتصف الليل
        return hour >= start || hour < end;
    }

    private static string BuildHandoffSummary(
        CustomerServiceConversation conv,
        CustomerServiceIntentCategory intent,
        string agentName,
        string? reason,
        string replyBody,
        string contextCard)
    {
        var sb = new StringBuilder();
        sb.AppendLine("نيّة: " + CustomerServiceIntentRouter.IntentLabelArabic(intent));
        sb.AppendLine("موظف AI: " + agentName);
        if (!string.IsNullOrWhiteSpace(reason))
        {
            sb.AppendLine("سبب التحويل: " + Truncate(reason.Trim(), 240));
        }

        sb.AppendLine("آخر رد AI: " + Truncate(replyBody, 400));
        sb.AppendLine("---");
        sb.Append(Truncate(contextCard, 900));
        return Truncate(sb.ToString().Trim(), 2000);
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

    private sealed class AiDecision
    {
        [JsonPropertyName("reply")]
        public string? Reply { get; set; }

        [JsonPropertyName("action")]
        public string? Action { get; set; }

        [JsonPropertyName("reason")]
        public string? Reason { get; set; }

        [JsonPropertyName("headline")]
        public string? Headline { get; set; }

        [JsonPropertyName("caption")]
        public string? Caption { get; set; }

        [JsonPropertyName("hashtags")]
        public string? Hashtags { get; set; }

        [JsonPropertyName("platform")]
        public string? Platform { get; set; }

        [JsonPropertyName("format")]
        public string? Format { get; set; }

        [JsonPropertyName("theme")]
        public string? Theme { get; set; }

        [JsonPropertyName("kind")]
        public string? Kind { get; set; }

        [JsonPropertyName("detail")]
        public string? Detail { get; set; }

        [JsonPropertyName("refer_role")]
        public string? ReferRole { get; set; }

        [JsonPropertyName("refer_summary")]
        public string? ReferSummary { get; set; }

        [JsonPropertyName("report_period")]
        public string? ReportPeriod { get; set; }

        [JsonPropertyName("report_title")]
        public string? ReportTitle { get; set; }

        [JsonPropertyName("report_summary")]
        public string? ReportSummary { get; set; }

        [JsonPropertyName("board_model")]
        public string? BoardModel { get; set; }

        [JsonPropertyName("routeros_version")]
        public object? RouterOsVersion { get; set; }

        [JsonPropertyName("script")]
        public string? Script { get; set; }

        [JsonPropertyName("warnings")]
        public string? Warnings { get; set; }

        [JsonPropertyName("assumptions")]
        public string? Assumptions { get; set; }

        [JsonPropertyName("verdict")]
        public string? Verdict { get; set; }

        [JsonPropertyName("review_notes")]
        public string? ReviewNotes { get; set; }
    }
}
