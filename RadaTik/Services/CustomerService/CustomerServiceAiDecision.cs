using System.Text.Json.Serialization;

namespace RadaTik.Services.CustomerService;

/// <summary>نتيجة قرار LLM لموظف خدمة العملاء (رد + إجراء مقترح).</summary>
public sealed class CustomerServiceAiDecision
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
