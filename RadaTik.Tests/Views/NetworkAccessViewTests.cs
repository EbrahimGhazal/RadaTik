using Xunit;

namespace RadaTik.Tests.Views;

public sealed class NetworkAccessViewTests
{
    [Fact]
    public void NetworkAccessPages_AreLinkedFromCompanyAdminNetworkNav()
    {
        string catalog = File.ReadAllText(Find("RadaTik", "Navigation", "CompanySidebarCatalog.cs"));
        string routes = File.ReadAllText(Find("RadaTik", "Routing", "RouteMappingExtensions.AccountAndCompanyAdmin.cs"));
        string index = File.ReadAllText(Find("RadaTik", "Areas", "CompanyAdmin", "Views", "NetworkAccess", "Index.cshtml"));
        string nav = File.ReadAllText(Find("RadaTik", "Areas", "CompanyAdmin", "Views", "NetworkAccess", "_NetworkAccessNav.cshtml"));
        string hotspot = File.ReadAllText(Find("RadaTik", "Areas", "CompanyAdmin", "Views", "NetworkAccess", "Hotspot.cshtml"));
        string radius = File.ReadAllText(Find("RadaTik", "Areas", "CompanyAdmin", "Views", "NetworkAccess", "Radius.cshtml"));

        Assert.Contains("admin-network-access", catalog);
        Assert.Contains("networkManager-network-access", routes);
        Assert.Contains("سجل عناوين الشبكة", index);
        Assert.Contains("سجل العناوين", nav);
        Assert.Contains("Hotspot", hotspot);
        Assert.Contains("RADIUS", radius);
        Assert.DoesNotContain("!important", File.ReadAllText(Find("RadaTik", "wwwroot", "css", "network-access.css")));
    }

    private static string Find(params string[] parts)
    {
        string dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            string candidate = Path.Combine(new[] { dir }.Concat(parts).ToArray());
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = Directory.GetParent(dir)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("File not found: " + string.Join("/", parts));
    }
}
