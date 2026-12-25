using Xunit;

namespace RadaTik.Tests.Views;

public sealed class ClientInfoImportViewTests
{
    [Fact]
    public void CompanyAdminClientsIndex_UsesAjaxClientInfoImport()
    {
        string view = ClientsIndexViewSource.ReadAdminIndex();
        Assert.Contains("ImportClientInfoFromFileJson", view);
        Assert.Contains("clientInfoImportForm", view);
        Assert.Contains("نجاح الاستيراد", view);
        Assert.Contains("فشل الاستيراد", view);
    }

    [Fact]
    public void InfoFileImportController_HasGetRedirectGuard()
    {
        string src = File.ReadAllText(FindFile("RadaTik", "Controllers", "ClientsController.InfoFileImport.cs"));
        Assert.Contains("[HttpGet]", src);
        Assert.Contains("ImportClientInfoFromFileJson", src);
        Assert.Contains("RedirectToRoute(\"networkManager-clients\"", src);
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

        throw new FileNotFoundException("لم يتم العثور على ملف استيراد معلومات المشتركين: " + Path.Combine(relativeParts));
    }
}
