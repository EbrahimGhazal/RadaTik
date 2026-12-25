using RadaTik.Security;
using Xunit;

namespace RadaTik.Tests.Security;

public sealed class HardeningFollowUpTests
{
    [Fact]
    public void CopyCredentials_RequiresPostAndAntiForgery()
    {
        string source = File.ReadAllText(Find("RadaTik", "Controllers", "ClientsController.CopyCredentials.cs"));
        Assert.Contains("[HttpPost]", source);
        Assert.Contains("[ValidateAntiForgeryToken]", source);
        Assert.DoesNotContain("[HttpGet]", source);
    }

    [Fact]
    public void ShamCashLookup_IsPostOnlyAndDoesNotEchoFullNameOnGet()
    {
        string controller = File.ReadAllText(Find("RadaTik", "Controllers", "ShamCashApiPayController.cs"));
        Assert.Contains("[HttpPost(\"renew\")]", controller);
        Assert.DoesNotContain("PreviewBySubscriberCodeAsync(code, ct)", controller);
        Assert.Contains("PublicFormPolicy", controller);
        Assert.Contains("[HttpPost(\"start.json\")]", controller);
        int startJson = controller.IndexOf("StartJson", StringComparison.Ordinal);
        Assert.True(startJson > 0);
        Assert.Contains("PublicFormPolicy", controller[Math.Max(0, startJson - 180)..startJson]);

        string confirm = File.ReadAllText(Find("RadaTik", "Views", "ShamCashApiPay", "Confirm.cshtml"));
        Assert.Contains("MaskSubscriberName", confirm);
    }

    [Fact]
    public void ProductionTwoFactor_RemainsOptional()
    {
        string production = File.ReadAllText(Find("RadaTik", "appsettings.Production.json"));
        Assert.Contains("\"EnforceForRoles\": []", production);

        string defaults = File.ReadAllText(Find("RadaTik", "appsettings.json"));
        if (defaults.Contains("EnforceForRoles", StringComparison.Ordinal))
        {
            Assert.Contains("\"EnforceForRoles\": []", defaults);
        }

        string repair = File.ReadAllText(Find("RadaTik", "Data", "SchemaColumnRepair.cs"));
        Assert.Contains("TwoFactorDefaultOff", repair);
        Assert.Contains("SET [TwoFactorEnabled] = 0", repair);

        string settings = File.ReadAllText(Find("RadaTik", "Views", "Shared", "Components", "TwoFactorSettings", "Default.cshtml"));
        Assert.Contains("غير مفعّل افتراضياً", settings);
    }

    [Fact]
    public void EmployeeArea_IsCoveredByGrantedPageFilter()
    {
        string source = File.ReadAllText(Find("RadaTik", "Security", "EmployeePageAccess.cs"));
        Assert.Contains("companyEmployee", source);
        Assert.Contains("IsEmployeeSelfServiceController", source);
    }

    [Fact]
    public void EmployeeShell_ShowsMobileDock()
    {
        string shell = File.ReadAllText(Find("RadaTik", "Views", "Shared", "_Shell.cshtml"));
        Assert.Contains("_EmployeeMobileDock", shell);
        Assert.Contains("_CompanyAdminMobileDock", shell);
        Assert.Contains("rt-skip-link", shell);

        string dock = File.ReadAllText(Find("RadaTik", "Areas", "CompanyEmployee", "Views", "Shared", "_EmployeeMobileDock.cshtml"));
        Assert.Contains("employee-dashboard", dock);
        Assert.Contains("مشتركون", dock);

        string adminDock = File.ReadAllText(Find("RadaTik", "Areas", "CompanyAdmin", "Views", "Shared", "_CompanyAdminMobileDock.cshtml"));
        Assert.Contains("networkManager-dashboard", adminDock);
        Assert.Contains("networkManager-operations-hub", adminDock);
    }

    [Fact]
    public void CalibrationMonitor_RequiresAuthenticatedSession()
    {
        string hub = File.ReadAllText(Find("RadaTik", "Hubs", "CalibrationHub.cs"));
        Assert.Contains("JoinMonitor", hub);
        Assert.Contains("IsAuthenticated != true", hub);
    }

    [Fact]
    public void LiveLayouts_UseBootstrapRtl()
    {
        string chrome = File.ReadAllText(Find("RadaTik", "Views", "Shared", "_AreaChromeLayout.cshtml"));
        Assert.Contains("cascade-vendor-bootstrap.css", chrome);
        Assert.Contains("bootstrap.rtl.min.css", chrome);
        Assert.DoesNotContain("bootstrap/css/bootstrap.min.css", chrome);
        Assert.Contains("~/lib/bootstrap/css/bootstrap.rtl.min.css", chrome);
        Assert.DoesNotContain("cdn.jsdelivr.net/npm/bootstrap@5.3.8/dist/css/bootstrap.rtl.min.css", chrome);

        string vendor = File.ReadAllText(Find("RadaTik", "wwwroot", "css", "cascade-vendor-bootstrap.css"));
        Assert.Contains("@layer vendor", vendor);
        Assert.Contains("layer(vendor)", vendor);
        Assert.Contains("bootstrap.rtl.min.css", vendor);

        foreach (string layout in new[]
        {
            Find("RadaTik", "Views", "Shared", "_AuthLayout.cshtml"),
            Find("RadaTik", "Views", "Shared", "_Layout.cshtml"),
            Find("RadaTik", "Views", "Shared", "_CalibrateFieldLayout.cshtml"),
            Find("RadaTik", "Areas", "SystemAdmin", "Views", "Shared", "_SetupLayout.cshtml")
        })
        {
            string html = File.ReadAllText(layout);
            Assert.Contains("cascade-vendor-bootstrap.css", html);
            Assert.DoesNotContain("cdn.jsdelivr.net/npm/bootstrap@5.3.8/dist/css/bootstrap.rtl.min.css", html);
        }
    }

    private static string Find(params string[] relativeParts)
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
