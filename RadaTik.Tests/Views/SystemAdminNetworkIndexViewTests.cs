using Xunit;

namespace RadaTik.Tests.Views;

public sealed class SystemAdminNetworkIndexViewTests
{
    [Fact]
    public void NetworkIndex_KeepsIdentityAndUsesCompactFiltersAndIconActions()
    {
        string view = File.ReadAllText(FindFile("RadaTik", "Areas", "SystemAdmin", "Views", "Network", "Index.cshtml"));
        Assert.Contains("sys-hero", view);
        Assert.Contains("sysadmin-network-stat-strip", view);
        Assert.Contains("sysadmin-network-filters", view);
        Assert.Contains("sysadmin-network-table", view);
        Assert.Contains("title=\"التفاصيل\"", view);
        Assert.Contains("aria-label=\"تجميد @company.Name\"", view);
        Assert.Contains("sysadmin-network-gov", view);
        Assert.DoesNotContain("col-12 col-md-6 col-lg-3", view);

        string css = File.ReadAllText(FindFile("RadaTik", "wwwroot", "areas", "SystemAdmin", "css", "area.css"));
        Assert.Contains(".sysadmin-stat-chip", css);
        Assert.Contains("position: sticky", css);
        Assert.Contains(".sysadmin-network-index .sysadmin-actions .btn", css);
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

        throw new FileNotFoundException(Path.Combine(relativeParts));
    }
}
