using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;

namespace RadaTik.Services.CustomerService;

public sealed class SocialPostCopyWriter(
    ApplicationDbContext db,
    IHttpClientFactory httpClientFactory,
    IConfiguration configuration,
    ILogger<SocialPostCopyWriter> logger) : ISocialPostCopyWriter
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<SocialPostCopyResult> WriteAsync(SocialPostCopyRequest request, CancellationToken ct = default)
    {
        SocialPostCopyResult fallback = BuildFallback(request);
        try
        {
            SocialPostCopyResult? ai = await TryWriteWithLlmAsync(request, ct);
            if (ai == null)
            {
                return fallback;
            }

            return MergeWithPackages(ai, request, fallback);
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Social post AI copy failed; using template fallback");
            return fallback;
        }
    }

    private static SocialPostCopyResult MergeWithPackages(
        SocialPostCopyResult ai,
        SocialPostCopyRequest request,
        SocialPostCopyResult fallback)
    {
        IReadOnlyList<string> body = ai.BodyLines.Count > 0
            ? ai.BodyLines
            : request.PackageLines.Count > 0
                ? request.PackageLines
                : fallback.BodyLines;

        return new SocialPostCopyResult
        {
            Headline = Truncate(FirstNonEmpty(ai.Headline, fallback.Headline)!, 80),
            Caption = Truncate(FirstNonEmpty(ai.Caption, fallback.Caption)!, 2000),
            Subheadline = TruncateNullable(FirstNonEmpty(ai.Subheadline, fallback.Subheadline), 120),
            Hashtags = TruncateNullable(FirstNonEmpty(ai.Hashtags, fallback.Hashtags), 500),
            BadgeText = TruncateNullable(FirstNonEmpty(ai.BadgeText, fallback.BadgeText), 40),
            BodyLines = body.Take(8).Select(l => Truncate(l, 80)).ToList(),
            FooterNote = TruncateNullable(FirstNonEmpty(ai.FooterNote, fallback.FooterNote), 120)
        };
    }

    private static SocialPostCopyResult BuildFallback(SocialPostCopyRequest request)
    {
        string company = string.IsNullOrWhiteSpace(request.CompanyName) ? "شركتنا" : request.CompanyName.Trim();
        string topic = string.IsNullOrWhiteSpace(request.Topic) ? "إعلان هام" : request.Topic.Trim();
        string? detail = string.IsNullOrWhiteSpace(request.Detail) ? null : request.Detail.Trim();

        return request.Kind switch
        {
            SocialPostKind.PaymentDue => new SocialPostCopyResult
            {
                BadgeText = "موعد التسديد",
                Headline = detail != null ? $"التسديد قبل {detail}" : "تذكير بموعد التسديد",
                Subheadline = topic.Contains("تسديد", StringComparison.Ordinal) ? null : topic,
                Caption =
                    $"عزيزي المشترك،\nنذكّركم بموعد تسديد الاشتراك{(detail != null ? $" قبل {detail}" : "")}.\n" +
                    "تجدون أسعار الباقات أدناه. شكراً لثقتكم بـ" + company + ".",
                Hashtags = "#تجديد #اشتراك #إنترنت",
                BodyLines = request.PackageLines,
                FooterNote = "للتسديد تواصلوا معنا عبر القنوات المعتمدة"
            },
            SocialPostKind.Greeting => new SocialPostCopyResult
            {
                BadgeText = "تهنئة",
                Headline = Truncate(topic, 80),
                Subheadline = detail ?? "كل عام وأنتم بخير",
                Caption =
                    $"تتقدم {company} بأطيب التهاني بمناسبة {topic}" +
                    (detail != null ? $"\n{detail}" : "") +
                    "\nدمتم بخير وسعادة، وشكراً لثقتكم.",
                Hashtags = "#تهنئة #مناسبة #مجتمع",
                BodyLines = [],
                FooterNote = company
            },
            SocialPostKind.Offer => new SocialPostCopyResult
            {
                BadgeText = "عرض خاص",
                Headline = Truncate(topic, 80),
                Subheadline = detail ?? "لفترة محدودة",
                Caption =
                    $"عرض من {company}:\n{topic}" +
                    (detail != null ? $"\n{detail}" : "") +
                    "\nراجعوا أسعار الباقات أدناه واغتنموا الفرصة.",
                Hashtags = "#عرض #تخفيض #إنترنت",
                BodyLines = request.PackageLines,
                FooterNote = "العرض وفق الشروط المعتمدة لدى الشركة"
            },
            _ => new SocialPostCopyResult
            {
                BadgeText = "إعلان",
                Headline = Truncate(topic, 80),
                Subheadline = detail,
                Caption = detail != null ? $"{topic}\n{detail}\n— {company}" : $"{topic}\n— {company}",
                Hashtags = "#إنترنت #خدمة",
                BodyLines = request.PackageLines,
                FooterNote = company
            }
        };
    }

    private async Task<SocialPostCopyResult?> TryWriteWithLlmAsync(SocialPostCopyRequest request, CancellationToken ct)
    {
        NetworkCustomerServiceSettings? settings = await db.NetworkCustomerServiceSettings.AsNoTracking()
            .FirstOrDefaultAsync(s => s.NetworkId == request.NetworkId, ct);

        string? apiKey = ResolveApiKey(settings);
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return null;
        }

        string baseUrl = (settings?.AiApiBaseUrl
                ?? configuration["CustomerServiceAi:BaseUrl"]
                ?? "https://generativelanguage.googleapis.com/v1beta/openai")
            .TrimEnd('/');
        string model = string.IsNullOrWhiteSpace(settings?.AiModel)
            ? (configuration["CustomerServiceAi:Model"] ?? "gemini-3.6-flash")
            : settings!.AiModel!.Trim();

        string packagesBlock = request.PackageLines.Count == 0
            ? "(لا توجد باقات مُدرجة)"
            : string.Join("\n", request.PackageLines.Select(p => "- " + p));

        string kindLabel = request.Kind switch
        {
            SocialPostKind.PaymentDue => "موعد تسديد اشتراك إنترنت",
            SocialPostKind.Greeting => "تهنئة بمناسبة دينية أو وطنية",
            SocialPostKind.Offer => "عرض تخفيض / مجاني / ترويجي",
            _ => "إعلان عام"
        };

        string system =
            "أنت كاتب إعلانات عربية لشركة إنترنت. أعد JSON فقط:\n" +
            "{\"headline\":\"عنوان قصير للصورة\",\"subheadline\":\"سطر فرعي اختياري\",\"caption\":\"نص المنشور\"," +
            "\"hashtags\":\"#وسم1 #وسم2\",\"badge\":\"شارة قصيرة\",\"footer\":\"تذييل قصير\",\"body_lines\":[\"سطر1\",\"سطر2\"]}\n" +
            "قواعد: عربية فصحى مبسّطة راقية، بدون اختلاق أسعار خارج القائمة، headline ≤ 40 حرفاً تقريباً، " +
            "caption جاهز للنسخ، body_lines لأسعار الباقات إن وُجدت (نفس الأرقام المعطاة).";

        string user =
            $"الشركة: {request.CompanyName}\nالنوع: {kindLabel}\nالموضوع: {request.Topic}\n" +
            $"تفاصيل إضافية: {request.Detail ?? "—"}\nأسعار الباقات:\n{packagesBlock}";

        bool gemini = model.Contains("gemini", StringComparison.OrdinalIgnoreCase)
                      || baseUrl.Contains("generativelanguage.googleapis.com", StringComparison.OrdinalIgnoreCase);
        object[] messages =
        [
            new { role = "system", content = system },
            new { role = "user", content = user }
        ];
        object payload = gemini
            ? new { model, temperature = 0.55, messages }
            : new { model, temperature = 0.55, response_format = new { type = "json_object" }, messages };

        HttpClient client = httpClientFactory.CreateClient("CustomerServiceAi");
        using var req = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/chat/completions");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        using HttpResponseMessage resp = await client.SendAsync(req, ct);
        string body = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
        {
            logger.LogWarning("Social copy LLM HTTP {Status}: {Body}", (int)resp.StatusCode, Truncate(body, 300));
            return null;
        }

        using JsonDocument doc = JsonDocument.Parse(body);
        string? content = doc.RootElement
            .GetProperty("choices")[0]
            .GetProperty("message")
            .GetProperty("content")
            .GetString();
        if (string.IsNullOrWhiteSpace(content))
        {
            return null;
        }

        LlmCopyDto? dto = null;
        string jsonCandidate = content.Trim();
        int start = jsonCandidate.IndexOf('{');
        int end = jsonCandidate.LastIndexOf('}');
        if (start >= 0 && end > start)
        {
            jsonCandidate = jsonCandidate[start..(end + 1)];
        }

        try
        {
            dto = JsonSerializer.Deserialize<LlmCopyDto>(jsonCandidate, JsonOpts);
        }
        catch (JsonException ex)
        {
            logger.LogDebug(ex, "Social copy LLM JSON parse skipped");
        }

        if (dto == null || string.IsNullOrWhiteSpace(dto.Headline))
        {
            return null;
        }

        List<string> lines = dto.BodyLines?
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Select(l => l.Trim())
            .Take(8)
            .ToList()
            ?? [];

        if (lines.Count == 0 && request.PackageLines.Count > 0)
        {
            lines = request.PackageLines.ToList();
        }

        return new SocialPostCopyResult
        {
            Headline = dto.Headline.Trim(),
            Caption = string.IsNullOrWhiteSpace(dto.Caption) ? dto.Headline.Trim() : dto.Caption.Trim(),
            Subheadline = string.IsNullOrWhiteSpace(dto.Subheadline) ? null : dto.Subheadline.Trim(),
            Hashtags = string.IsNullOrWhiteSpace(dto.Hashtags) ? null : dto.Hashtags.Trim(),
            BadgeText = string.IsNullOrWhiteSpace(dto.Badge) ? null : dto.Badge.Trim(),
            BodyLines = lines,
            FooterNote = string.IsNullOrWhiteSpace(dto.Footer) ? null : dto.Footer.Trim()
        };
    }

    private string? ResolveApiKey(NetworkCustomerServiceSettings? settings)
    {
        if (!string.IsNullOrWhiteSpace(settings?.AiApiKey))
        {
            return settings.AiApiKey.Trim();
        }

        return configuration["CustomerServiceAi:ApiKey"]
               ?? configuration["OpenAI:ApiKey"]
               ?? configuration["CustomerService:AiApiKey"];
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

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..(max - 1)] + "…";

    private static string? TruncateNullable(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null : Truncate(value.Trim(), max);

    private sealed class LlmCopyDto
    {
        [JsonPropertyName("headline")]
        public string? Headline { get; set; }

        [JsonPropertyName("subheadline")]
        public string? Subheadline { get; set; }

        [JsonPropertyName("caption")]
        public string? Caption { get; set; }

        [JsonPropertyName("hashtags")]
        public string? Hashtags { get; set; }

        [JsonPropertyName("badge")]
        public string? Badge { get; set; }

        [JsonPropertyName("footer")]
        public string? Footer { get; set; }

        [JsonPropertyName("body_lines")]
        public List<string>? BodyLines { get; set; }
    }
}
