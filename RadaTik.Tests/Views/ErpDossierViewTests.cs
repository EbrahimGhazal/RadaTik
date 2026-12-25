using Xunit;

namespace RadaTik.Tests.Views;

public sealed class ErpDossierViewTests
{
    [Fact]
    public void ErpDossierIndex_IncludesSearchAndErpLink()
    {
        string view = File.ReadAllText(FindView("Areas", "CompanyAdmin", "Views", "ErpDossier", "Index.cshtml"));
        Assert.Contains("networkManager-erp-dossier-employee", view);
        Assert.Contains("networkManager-erp-dossier-subscriber", view);
        Assert.Contains("الأضابير الإلكترونية", view);
        Assert.Contains("erp-dossier.css", view);
    }

    [Fact]
    public void ErpHub_LinksToDossierModule()
    {
        string view = File.ReadAllText(FindView("Areas", "CompanyAdmin", "Views", "ErpHub", "Index.cshtml"));
        Assert.Contains("networkManager-erp-dossier", view);
        Assert.Contains("الأضابير الإلكترونية", view);
    }

    [Fact]
    public void EmployeeDossier_HasTimelineTabs()
    {
        string view = File.ReadAllText(FindView("Areas", "CompanyAdmin", "Views", "ErpDossier", "Employee.cshtml"));
        Assert.Contains("tab-timeline", view);
        Assert.Contains("الزيادات", view);
        Assert.Contains("مكافآت/عقوبات", view);
        Assert.Contains("_EventTimeline", view);
    }

    [Fact]
    public void SubscriberDossier_HasOpsTabs()
    {
        string view = File.ReadAllText(FindView("Areas", "CompanyAdmin", "Views", "ErpDossier", "Subscriber.cshtml"));
        Assert.Contains("تغيير السرعة", view);
        Assert.Contains("الصيانة", view);
        Assert.Contains("التركيب", view);
        Assert.Contains("التغذية", view);
        Assert.Contains("الحضور", view);
        Assert.Contains("tab-activity", view);
        Assert.Contains("_SubscriberPresencePanel", view);
        Assert.Contains("subscriber-presence.css", view);
    }

    [Fact]
    public void SubscriberPresencePanel_HasStripAndFilter()
    {
        string view = File.ReadAllText(FindView("Views", "Shared", "_SubscriberPresencePanel.cshtml"));
        Assert.Contains("ساعات الإنترنت", view);
        Assert.Contains("أيام التطبيق", view);
        Assert.Contains("بين تاريخين", view);
        Assert.Contains("dossier-presence-strip", view);
        Assert.Contains("dossier-presence-strip__hours", view);
        Assert.Contains("is-future", view);
        Assert.Contains("متبقّي", view);
    }

    [Fact]
    public void ClientPortalHome_HasPresencePanel()
    {
        string view = File.ReadAllText(FindView("Areas", "ClientPortal", "Views", "ClientPortal", "Index.cshtml"));
        Assert.Contains("_SubscriberPresencePanel", view);
        Assert.Contains("سجل اتصالك", view);
        Assert.Contains("subscriber-presence.css", view);
    }

    private static string FindView(params string[] relativeParts)
    {
        string? dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            string candidate = Path.Combine(new[] { dir, "RadaTik" }.Concat(relativeParts).ToArray());
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = Directory.GetParent(dir)?.FullName;
        }

        throw new FileNotFoundException("لم يتم العثور على العرض: " + Path.Combine(relativeParts));
    }
}
