using Xunit;

namespace RadaTik.Tests.Views;

public sealed class ClientsIndexSplitViewTests
{
    [Fact]
    public void Index_DelegatesStatsAndMarkupToServicePartials()
    {
        string index = File.ReadAllText(Find("Areas", "CompanyAdmin", "Views", "Clients", "Index.cshtml"));
        string combined = ClientsIndexViewSource.ReadAdminIndex();

        Assert.Contains("ClientsIndexViewState.From", index);
        Assert.Contains("_ClientsIndexChrome.cshtml", index);
        Assert.Contains("_ClientsIndexStats.cshtml", index);
        Assert.Contains("_ClientsIndexTable.cshtml", index);
        Assert.Contains("_ClientsIndexModals.cshtml", index);
        Assert.Contains("_ClientsIndexScripts.cshtml", index);
        Assert.DoesNotContain("totalClients++", combined);
        Assert.DoesNotContain("حساب الإحصائيات في مرور واحد", combined);
        Assert.Contains("إجمالي {totalClients}", combined);
        Assert.Contains("clientsOpsToolbar", combined);
        Assert.Contains("bulkTopUpModal", combined);
    }

    private static string Find(params string[] relativeParts)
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

        throw new FileNotFoundException(Path.Combine(relativeParts));
    }
}
