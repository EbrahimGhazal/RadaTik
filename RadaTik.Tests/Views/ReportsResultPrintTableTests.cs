using Xunit;

namespace RadaTik.Tests.Views;

public sealed class ReportsResultPrintTableTests
{
    [Fact]
    public void ResultPrintCss_KeepsHeaderAndBodyInOneTableForEveryReport()
    {
        string view = File.ReadAllText(FindFile(
            "RadaTik", "Areas", "CompanyAdmin", "Views", "Reports", "Result.cshtml"));

        Assert.Contains(".report-print-area table thead", view);
        Assert.Contains("display: table-header-group !important;", view);
        Assert.Contains(".report-print-area table tbody", view);
        Assert.Contains("display: table-row-group !important;", view);
        Assert.Contains("report-print-tables.css", view);
        Assert.DoesNotContain("data-report-kind=\"2\"", view);
        Assert.DoesNotContain(
            ".report-table-shell .report-data-table,\r\n    .report-table-shell .report-data-table thead,\r\n    .report-table-shell .report-data-table tbody",
            view);
        Assert.DoesNotContain(
            ".report-table-shell .report-data-table,\n    .report-table-shell .report-data-table thead,\n    .report-table-shell .report-data-table tbody",
            view);
    }

    [Fact]
    public void SharedPrintCss_AlignsColumnsForAllReportTables()
    {
        string css = File.ReadAllText(FindFile("RadaTik", "wwwroot", "css", "report-print-tables.css"));
        Assert.Contains(".report-print-area table thead", css);
        Assert.Contains("display: table-header-group", css);
        Assert.Contains(".company-doc-sheet table tbody", css);
        Assert.Contains("display: table-row-group", css);

        string uiKit = File.ReadAllText(FindFile("RadaTik", "wwwroot", "css", "radtk-ui-kit.css"));
        Assert.Contains("html body table thead", uiKit);
        Assert.Contains("display: table-header-group !important;", uiKit);
        Assert.Contains("html body table tbody", uiKit);
        Assert.Contains("display: table-row-group !important;", uiKit);
    }

    [Theory]
    [InlineData("Warehouse", "Print.cshtml")]
    [InlineData("Payroll", "Print.cshtml")]
    [InlineData("MoneyDiary", "Print.cshtml")]
    [InlineData("MaterialSalesInvoices", "Print.cshtml")]
    [InlineData("MaterialPurchaseInvoices", "Print.cshtml")]
    public void StandalonePrintViews_KeepHeaderAndBodyInOneTable(string folder, string file)
    {
        string view = File.ReadAllText(FindFile(
            "RadaTik", "Areas", "CompanyAdmin", "Views", folder, file));
        Assert.Contains("display: table-header-group", view);
        Assert.Contains("display: table-row-group", view);
        Assert.Contains("display: table-cell", view);
    }

    [Fact]
    public void ClientsExportSelectedPrint_KeepsHeaderAndBodyInOneTable()
    {
        string view = File.ReadAllText(FindFile(
            "RadaTik", "Areas", "CompanyAdmin", "Views", "Clients", "ExportSelectedPrint.cshtml"));
        Assert.Contains("display: table-header-group", view);
        Assert.Contains("display: table-row-group", view);
    }

    [Fact]
    public void CollectionPointCompanyPdf_KeepsHeaderAndBodyInOneTable()
    {
        string view = File.ReadAllText(FindFile(
            "RadaTik", "Areas", "CollectionPoint", "Views", "CollectionPoint", "ExportCompanyPdf.cshtml"));
        Assert.Contains("display: table-header-group", view);
        Assert.Contains("display: table-row-group", view);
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

        throw new FileNotFoundException("لم يتم العثور على ملف التقارير: " + Path.Combine(relativeParts));
    }
}
