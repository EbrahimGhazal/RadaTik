using Xunit;

namespace RadaTik.Tests.Security;

public sealed class SecurityHeadersTests
{
    [Fact]
    public void PermissionsPolicy_AllowsSameOriginGeolocationForAddressPicker()
    {
        string text = File.ReadAllText(FindFile("RadaTik", "Middleware", "SecurityHeadersMiddleware.cs"));
        Assert.Contains("geolocation=(self)", text);
        Assert.DoesNotContain("geolocation=()", text);
        Assert.Contains("camera=()", text);
        Assert.Contains("microphone=(self)", text);
        Assert.Contains("Cross-Origin-Opener-Policy", text);
        Assert.Contains("same-origin", text);
        Assert.Contains("X-Frame-Options\", \"DENY\"", text);
        Assert.Contains("script-src 'self' 'unsafe-inline'", text);
        Assert.Contains("script-src-attr 'none'", text);
        Assert.Contains("https://cdn.jsdelivr.net", text);
        Assert.Contains("https://code.jquery.com", text);
        Assert.DoesNotContain("'unsafe-eval'", text);
        Assert.Contains("upgrade-insecure-requests", text);
        Assert.Contains("frame-ancestors 'none'", text);
        Assert.Contains("https://*.tile.openstreetmap.org", text);
        Assert.Contains("https://server.arcgisonline.com", text);
        Assert.Contains("https://*.arcgisonline.com", text);
        Assert.Contains("_enableReportOnly && !_enforceCsp", text);
    }

    [Fact]
    public void Production_EnforcesCspAndRestrictsHosts()
    {
        string text = File.ReadAllText(FindFile("RadaTik", "appsettings.Production.json"));
        Assert.Contains("\"Enforce\": true", text);
        Assert.Contains("\"EnableReportOnly\": false", text);
        Assert.Contains("SystemAdministrator", text);
        Assert.Contains("NetworkAdministrator", text);
        Assert.Contains("radatik.com", text);
        Assert.DoesNotContain("Password=", text);
    }

    [Fact]
    public void Program_EnablesGlobalAntiforgeryAndTightLockout()
    {
        string text = File.ReadAllText(FindFile("RadaTik", "Program.cs"));
        Assert.Contains("AutoValidateAntiforgeryTokenAttribute", text);
        Assert.Contains("MaxFailedAccessAttempts = 3", text);
        Assert.Contains("AddDays(14)", text);
        Assert.Contains("AttackSurfaceHardeningMiddleware", text);
    }

    private static string FindFile(params string[] relativeParts)
    {
        string? dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            string candidate = Path.Combine(new[] { dir }.Concat(relativeParts).ToArray());
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = Directory.GetParent(dir)?.FullName;
        }

        throw new FileNotFoundException("لم يتم العثور على الملف: " + Path.Combine(relativeParts));
    }
}
