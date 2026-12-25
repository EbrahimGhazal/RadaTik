using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Routing;
using RadaTik.Navigation;
using Xunit;

namespace RadaTik.Tests.Views;

public sealed class SharedEmployeeAdminViewsTests
{
    [Theory]
    [InlineData("Clients")]
    [InlineData("RequestsManagement")]
    [InlineData("Receiver")]
    [InlineData("Sector")]
    [InlineData("MikroTikServers")]
    public void EmployeeSharedController_FallsBackToAdminViews(string controller)
    {
        var expander = new CompanyEmployeeMikroTikViewLocationExpander();
        var context = CreateContext(controller);

        string[] locations = expander.ExpandViewLocations(context, ["/Areas/CompanyEmployee/Views/{1}/{0}.cshtml"]).ToArray();
        Assert.Contains("/Areas/CompanyAdmin/Views/{1}/{0}.cshtml", locations);
    }

    [Fact]
    public void EmployeeWarehouse_DoesNotFallBackToAdminViews()
    {
        var expander = new CompanyEmployeeMikroTikViewLocationExpander();
        var context = CreateContext("Warehouse");

        string[] locations = expander.ExpandViewLocations(context, ["/Areas/CompanyEmployee/Views/{1}/{0}.cshtml"]).ToArray();
        Assert.DoesNotContain("/Areas/CompanyAdmin/Views/{1}/{0}.cshtml", locations);
    }

    [Theory]
    [InlineData("Clients", "Details.cshtml")]
    [InlineData("Clients", "Edit.cshtml")]
    [InlineData("Clients", "ImportFromServer.cshtml")]
    [InlineData("RequestsManagement", "Index.cshtml")]
    [InlineData("Receiver", "Index.cshtml")]
    [InlineData("Sector", "Index.cshtml")]
    public void DuplicatedEmployeeViews_AreRemoved(string folder, string file)
    {
        Assert.False(File.Exists(Find("RadaTik", "Areas", "CompanyEmployee", "Views", folder, file)));
        Assert.True(File.Exists(Find("RadaTik", "Areas", "CompanyAdmin", "Views", folder, file)));
    }

    [Theory]
    [InlineData("Clients")]
    [InlineData("RequestsManagement")]
    [InlineData("Receiver")]
    [InlineData("Sector")]
    public void SharedAdminViews_KeepEmployeeLayout(string folder)
    {
        string viewStart = File.ReadAllText(Find("RadaTik", "Areas", "CompanyAdmin", "Views", folder, "_ViewStart.cshtml"));
        Assert.Contains("CompanyEmployee", viewStart);
        Assert.Contains("CompanyEmployee/Views/Shared/_Layout.cshtml", viewStart);
    }

    [Fact]
    public void SharedRequestAndReceiverViews_UseAreaAwareRoutes()
    {
        string requests = File.ReadAllText(Find("RadaTik", "Areas", "CompanyAdmin", "Views", "RequestsManagement", "Index.cshtml"));
        string receiver = File.ReadAllText(Find("RadaTik", "Areas", "CompanyAdmin", "Views", "Receiver", "Index.cshtml"));
        string sector = File.ReadAllText(Find("RadaTik", "Areas", "CompanyAdmin", "Views", "Sector", "Create.cshtml"));

        Assert.Contains("TenantAreaRoutes.RequestsManagement", requests);
        Assert.DoesNotContain("networkManager-requestsManagement", requests);
        Assert.Contains("TenantAreaRoutes.CurrentArea", receiver);
        Assert.DoesNotContain("area = \"CompanyAdmin\"", sector);
    }

    private static Microsoft.AspNetCore.Mvc.Razor.ViewLocationExpanderContext CreateContext(string controller)
    {
        var actionContext = new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor());
        return new Microsoft.AspNetCore.Mvc.Razor.ViewLocationExpanderContext(
            actionContext,
            viewName: "Index",
            controllerName: controller,
            areaName: "CompanyEmployee",
            pageName: null,
            isMainPage: true)
        {
            Values = new Dictionary<string, string?>()
        };
    }

    private static string Find(params string[] relativeParts)
    {
        string? dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            if (File.Exists(Path.Combine(dir, "RadaTik", "RadaTik.csproj")))
            {
                return Path.Combine(new[] { dir }.Concat(relativeParts).ToArray());
            }

            dir = Directory.GetParent(dir)?.FullName;
        }

        throw new FileNotFoundException("لم يتم العثور على جذر المشروع.");
    }
}
