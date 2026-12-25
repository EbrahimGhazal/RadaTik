using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RadaTik.Services.CustomerService;

public enum MikroTikScriptRiskLevel : byte
{
    Info = 0,
    High = 1,
    Critical = 2
}

public sealed class MikroTikScriptRiskFlag
{
    public string Code { get; init; } = string.Empty;
    public string Level { get; init; } = "info";
    public string Message { get; init; } = string.Empty;
}

public sealed class MikroTikScriptScanResult
{
    public IReadOnlyList<MikroTikScriptRiskFlag> Flags { get; init; } = [];
    public string WarningsText { get; init; } = string.Empty;
    public string RiskFlagsJson { get; init; } = "[]";
    public bool HasCritical { get; init; }
    public bool HasHigh { get; init; }
}

/// <summary>فحص ثابت لمخاطر سكربت RouterOS — لا يعتمد على LLM.</summary>
public static class MikroTikScriptSafetyScanner
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    private static readonly (string Code, MikroTikScriptRiskLevel Level, string Message, Regex Pattern)[] Rules =
    [
        ("reset_configuration", MikroTikScriptRiskLevel.Critical,
            "أمر reset-configuration يمسح إعدادات الجهاز بالكامل.",
            new Regex(@"reset-configuration", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        ("remove_admin_user", MikroTikScriptRiskLevel.Critical,
            "حذف/تعطيل مستخدم إداري قد يغلق الوصول للإدارة.",
            new Regex(@"(/user\s+(remove|disable)|/user\s+set\s+[^\n]*disabled=yes)", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        ("firewall_disable_all", MikroTikScriptRiskLevel.Critical,
            "تعطيل جدار الحماية أو مسح سلاسل filter بلا بديل خطير جداً.",
            new Regex(@"(/ip\s+firewall\s+filter\s+remove\s+\[?\s*find\s*\]?|/ip\s+firewall\s+filter\s+disable\s+\[?\s*find\s*\]?)", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        ("wide_pool_wipe", MikroTikScriptRiskLevel.Critical,
            "مسح pools أو عناوين واسعة بلا تحديد.",
            new Regex(@"(/ip\s+pool\s+remove\s+\[?\s*find\s*\]?|/ip\s+address\s+remove\s+\[?\s*find\s*\]?)", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        ("wan_input_accept", MikroTikScriptRiskLevel.High,
            "فتح input/forward من WAN قد يعرّض الجهاز للإنترنت.",
            new Regex(@"(/ip\s+firewall\s+filter\s+add[^\n]*(in-interface[^\n]*(wan|pppoe|ether1)|src-address=0\.0\.0\.0/0)[^\n]*action=accept)", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        ("unrestricted_nat", MikroTikScriptRiskLevel.High,
            "NAT غير مقيّد (masquerade بلا واجهة/سلسلة واضحة).",
            new Regex(@"(/ip\s+firewall\s+nat\s+add[^\n]*action=masquerade(?![^\n]*out-interface))", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        ("identity_or_password", MikroTikScriptRiskLevel.High,
            "تغيير identity أو كلمة مرور يؤثر على التشغيل والإدارة.",
            new Regex(@"(/system\s+identity\s+set|/user\s+set[^\n]*password=|/password)", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        ("discovery_disable_all", MikroTikScriptRiskLevel.High,
            "تعطيل discovery على كل الواجهات بشكل جماعي.",
            new Regex(@"(/ip\s+neighbor\s+discovery-settings\s+set[^\n]*discover-interface-list=none|/ip\s+neighbor\s+discovery\s+set[^\n]*discover=no)", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        ("reboot", MikroTikScriptRiskLevel.High,
            "إعادة تشغيل الجهاز تقطع الخدمة مؤقتاً.",
            new Regex(@"(/system\s+reboot)", RegexOptions.IgnoreCase | RegexOptions.Compiled))
    ];

    public static MikroTikScriptScanResult Scan(string? scriptBody)
    {
        string body = scriptBody ?? string.Empty;
        var flags = new List<MikroTikScriptRiskFlag>();
        foreach (var rule in Rules)
        {
            if (!rule.Pattern.IsMatch(body))
            {
                continue;
            }

            flags.Add(new MikroTikScriptRiskFlag
            {
                Code = rule.Code,
                Level = rule.Level switch
                {
                    MikroTikScriptRiskLevel.Critical => "critical",
                    MikroTikScriptRiskLevel.High => "high",
                    _ => "info"
                },
                Message = rule.Message
            });
        }

        bool hasCritical = flags.Any(f => f.Level == "critical");
        bool hasHigh = flags.Any(f => f.Level == "high");
        var sb = new StringBuilder();
        if (flags.Count == 0)
        {
            sb.Append("لم يُكتشف نمط Critical/High معروف في الفحص الثابت — راجع يدوياً قبل اللصق.");
        }
        else
        {
            foreach (MikroTikScriptRiskFlag f in flags)
            {
                sb.Append('[').Append(f.Level.ToUpperInvariant()).Append("] ")
                    .Append(f.Message).AppendLine();
            }
        }

        return new MikroTikScriptScanResult
        {
            Flags = flags,
            WarningsText = sb.ToString().Trim(),
            RiskFlagsJson = JsonSerializer.Serialize(flags, JsonOpts),
            HasCritical = hasCritical,
            HasHigh = hasHigh
        };
    }

    public static bool TryParseHasCritical(string? riskFlagsJson)
    {
        if (string.IsNullOrWhiteSpace(riskFlagsJson) || riskFlagsJson.Trim() == "[]")
        {
            return false;
        }

        try
        {
            List<MikroTikScriptRiskFlag>? flags =
                JsonSerializer.Deserialize<List<MikroTikScriptRiskFlag>>(riskFlagsJson, JsonOpts);
            return flags?.Any(f => string.Equals(f.Level, "critical", StringComparison.OrdinalIgnoreCase)) == true;
        }
        catch
        {
            return riskFlagsJson.Contains("critical", StringComparison.OrdinalIgnoreCase);
        }
    }
}
