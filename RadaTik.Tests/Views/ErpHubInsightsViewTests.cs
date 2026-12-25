using Xunit;

namespace RadaTik.Tests.Views;

public sealed class ErpHubInsightsViewTests
{
    [Fact]
    public void ErpHubIndex_RendersOperationalCharts()
    {
        string view = File.ReadAllText(FindView("Areas", "CompanyAdmin", "Views", "ErpHub", "Index.cshtml"));

        Assert.Contains("erpChartPeople", view);
        Assert.Contains("erpChartTasks", view);
        Assert.Contains("erpChartRewards", view);
        Assert.Contains("erpChartSales", view);
        Assert.Contains("erpChartJournals", view);
        Assert.Contains("erp-insight-meter", view);
        Assert.Contains("erpInsightsData", view);
        Assert.Contains("peopleLinks", view);
        Assert.Contains("networkManager-users-employees", view);
        Assert.Contains("networkManager-erp-customers", view);
        Assert.Contains("networkManager-erp-tasks", view);
        Assert.Contains("onClick: clickIndex", view);
        Assert.Contains("chart.js@4.4.4", view);
        Assert.Contains("نظرة تشغيلية", view);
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
