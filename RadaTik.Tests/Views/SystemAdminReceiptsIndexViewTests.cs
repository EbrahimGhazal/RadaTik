using Xunit;

namespace RadaTik.Tests.Views;

public sealed class SystemAdminReceiptsIndexViewTests
{
    [Fact]
    public void ReceiptsIndex_KeepsIdentityAndPaginatesTheLedger()
    {
        string view = File.ReadAllText(FindFile("RadaTik", "Areas", "SystemAdmin", "Views", "Receipts", "Index.cshtml"));
        Assert.Contains("sys-hero", view);
        Assert.Contains("sysadmin-receipts-stat-strip", view);
        Assert.Contains("sysadmin-receipts-filters", view);
        Assert.Contains("sysadmin-receipts-table", view);
        Assert.Contains("sysadmin-receipts-pager", view);
        Assert.Contains("ترقيم عمليات القبض", view);
        Assert.Contains("aria-label=\"عرض إيصال العملية #@r.SourceId\"", view);
        Assert.DoesNotContain("Items.Take(500)", view);
        Assert.DoesNotContain("col-md-4", view);

        string controller = File.ReadAllText(FindFile("RadaTik", "Areas", "SystemAdmin", "Controllers", "ReceiptsController.cs"));
        Assert.Contains("SystemAdminReceiptsIndex.Build", controller);
        Assert.DoesNotContain("Take(1000)", controller);

        string css = File.ReadAllText(FindFile("RadaTik", "wwwroot", "areas", "SystemAdmin", "css", "area.css"));
        Assert.Contains(".sysadmin-receipts-pager", css);
        Assert.Contains(".sysadmin-receipts-table thead th", css);
        Assert.Contains("position: sticky", css);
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
