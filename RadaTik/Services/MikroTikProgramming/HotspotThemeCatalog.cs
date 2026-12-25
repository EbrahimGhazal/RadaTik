namespace RadaTik.Services.MikroTikProgramming;

public sealed record HotspotThemeDefinition(string Key, string Title, string Accent, string Background);

public static class HotspotThemeCatalog
{
    public static readonly IReadOnlyList<HotspotThemeDefinition> All =
    [
        new("teal-clean", "تركوازي نظيف", "#0F766E", "#F3F7F5"),
        new("night-ops", "تشغيل ليلي", "#2DD4BF", "#0B1F1C"),
        new("amber-desk", "مكتب كهرماني", "#D7832E", "#FFF8F1"),
        new("tower-blue", "برج هادئ", "#0B5C56", "#E7F0ED")
    ];

    public static HotspotThemeDefinition Get(string? key) =>
        All.FirstOrDefault(t => string.Equals(t.Key, key, StringComparison.OrdinalIgnoreCase)) ?? All[0];

    public static string BuildLoginHtml(HotspotThemeDefinition theme, string companyName)
    {
        string title = System.Net.WebUtility.HtmlEncode(
            string.IsNullOrWhiteSpace(companyName) ? "تسجيل الدخول" : companyName.Trim());
        string accent = theme.Accent;
        string background = theme.Background;
        return $$"""
            <!DOCTYPE html>
            <html lang="ar" dir="rtl">
            <head>
              <meta charset="utf-8" />
              <meta name="viewport" content="width=device-width, initial-scale=1" />
              <title>{{title}}</title>
              <style>
                body { margin:0; font-family:Tahoma,Arial,sans-serif; background:{{background}}; color:#10141C; }
                .card { max-width:380px; margin:12vh auto; background:#fff; border-radius:16px; padding:28px; box-shadow:0 10px 30px rgba(15,23,42,.08); }
                h1 { margin:0 0 8px; color:{{accent}}; font-size:1.4rem; }
                p { color:#64748B; }
                input { width:100%; box-sizing:border-box; margin:8px 0; padding:10px 12px; border:1px solid #D8F3EE; border-radius:10px; }
                button { width:100%; margin-top:12px; padding:12px; border:0; border-radius:10px; background:{{accent}}; color:#fff; font-weight:700; }
              </style>
            </head>
            <body>
              <form class="card" name="login" action="$(link-login-only)" method="post">
                <h1>{{title}}</h1>
                <p>أدخل بيانات الدخول للمتابعة.</p>
                <input type="hidden" name="dst" value="$(link-orig)" />
                <input type="hidden" name="popup" value="true" />
                <input type="text" name="username" placeholder="اسم المستخدم" autocomplete="username" />
                <input type="password" name="password" placeholder="كلمة المرور" autocomplete="current-password" />
                <button type="submit">دخول</button>
              </form>
            </body>
            </html>
            """;
    }
}
