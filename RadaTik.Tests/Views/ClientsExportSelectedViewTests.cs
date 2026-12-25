using Xunit;

namespace RadaTik.Tests.Views;

public sealed class ClientsExportSelectedViewTests
{
    [Fact]
    public void ClientsIndex_HasExportSelectedButtons()
    {
        string view = ClientsIndexViewSource.ReadAdminIndex();
        Assert.Contains("btnExportSelectedExcel", view);
        Assert.Contains("btnExportSelectedPdf", view);
        Assert.Contains("ExportSelectedExcel", view);
        Assert.Contains("ExportSelectedPrint", view);
        Assert.Contains("تصدير Excel للمحددين", view);
        Assert.Contains("تصدير PDF للمحددين", view);
    }

    [Fact]
    public void ExportSelectedPrint_IsPrintFriendly()
    {
        string view = File.ReadAllText(FindView("Areas", "CompanyAdmin", "Views", "Clients", "ExportSelectedPrint.cshtml"));
        Assert.Contains("window.print()", view);
        Assert.Contains("حفظ PDF", view);
        Assert.Contains("SelectedClientsExportViewModel", view);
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
