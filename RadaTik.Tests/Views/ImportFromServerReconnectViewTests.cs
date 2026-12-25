using Xunit;

namespace RadaTik.Tests.Views;

public sealed class ImportFromServerReconnectViewTests
{
    [Fact]
    public void CompanyAdminImportFromServer_HasReconnectButtonAndEndpoint()
    {
        string view = File.ReadAllText(FindFile("RadaTik", "Areas", "CompanyAdmin", "Views", "Clients", "ImportFromServer.cshtml"));
        Assert.Contains("btn-reconnect-server", view);
        Assert.Contains("اعادة الاتصال", view);
        Assert.Contains("ImportFromServerReconnectJson", view);
        Assert.Contains("reconnectServer", view);
        Assert.Contains("AbortSignal.timeout(180000)", view);
        Assert.Contains("expectedBillableCount", view);
    }

    [Fact]
    public void CompanyEmployeeImportFromServer_HasReconnectButtonAndEndpoint()
    {
        string view = File.ReadAllText(FindFile("RadaTik", "Areas", "CompanyAdmin", "Views", "Clients", "ImportFromServer.cshtml"));
        string viewStart = File.ReadAllText(FindFile("RadaTik", "Areas", "CompanyAdmin", "Views", "Clients", "_ViewStart.cshtml"));
        Assert.Contains("CompanyEmployee", viewStart);
        Assert.Contains("btn-reconnect-server", view);
        Assert.Contains("اعادة الاتصال", view);
        Assert.Contains("ImportFromServerReconnectJson", view);
        Assert.Contains("reconnectServer", view);
        Assert.Contains("AbortSignal.timeout(180000)", view);
        Assert.Contains("expectedBillableCount", view);
    }

    [Fact]
    public void ImportController_ExposesReconnectJsonAction()
    {
        string src = File.ReadAllText(FindFile("RadaTik", "Controllers", "ClientsController.ImportAndApi.cs"));
        Assert.Contains("ImportFromServerReconnectJson", src);
        Assert.Contains("ReconnectServerPreviewAsync", src);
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

        throw new FileNotFoundException(string.Join(Path.DirectorySeparatorChar, relativeParts));
    }
}
