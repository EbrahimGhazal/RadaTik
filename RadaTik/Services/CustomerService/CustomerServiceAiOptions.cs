namespace RadaTik.Services.CustomerService;

/// <summary>إعدادات عامة لموظف AI (يمكن تجاوزها لكل شبكة).</summary>
public sealed class CustomerServiceAiOptions
{
    public const string SectionName = "CustomerServiceAi";

    /// <summary>مفتاح Gemini / OpenAI أو مزود متوافق.</summary>
    public string? ApiKey { get; set; }

    /// <summary>مثال Gemini: https://generativelanguage.googleapis.com/v1beta/openai</summary>
    public string BaseUrl { get; set; } = "https://generativelanguage.googleapis.com/v1beta/openai";

    public string Model { get; set; } = "gemini-3.6-flash";

    public int TimeoutSeconds { get; set; } = 90;
}
