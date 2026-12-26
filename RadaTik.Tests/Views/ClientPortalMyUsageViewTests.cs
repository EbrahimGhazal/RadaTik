using Xunit;

namespace RadaTik.Tests.Views;

public sealed class ClientPortalMyUsageViewTests
{
    [Fact]
    public void MyUsage_ShowsClearMonthlyHeroDailyChartAndMonthCards()
    {
        string view = File.ReadAllText(FindFile("RadaTik", "Areas", "ClientPortal", "Views", "ClientPortal", "MyUsage.cshtml"));
        Assert.Contains("client-portal-usage.css", view);
        Assert.Contains("usage-hero", view);
        Assert.Contains("هذا الشهر", view);
        Assert.Contains("أيام هذا الشهر", view);
        Assert.Contains("client-usage-daily-chart", view);
        Assert.Contains("usage-month", view);
        Assert.Contains("سجل الأشهر", view);
        Assert.Contains("DailyChartJson", view);
        Assert.Contains("AvailablePlans", view);
        Assert.DoesNotContain("client-usage-table", view);
        Assert.DoesNotContain("ج.ب</th>", view);
        Assert.DoesNotContain("style=\"font-size:1rem;\"", view);
    }

    [Fact]
    public void UsageCss_FitsCompactScreensAndKeepsTabularNumbers()
    {
        string css = File.ReadAllText(FindFile("RadaTik", "wwwroot", "css", "client-portal-usage.css"));
        Assert.Contains(".usage-hero", css);
        Assert.Contains(".usage-month__bar", css);
        Assert.Contains("font-variant-numeric: tabular-nums", css);
        Assert.Contains("@media (max-width: 575.98px)", css);
        Assert.Contains("overflow-x: hidden", css);
        Assert.Contains("[data-theme=\"dark\"] .usage-hero", css);
    }

    [Fact]
    public void MyUsageAction_LoadsDailyChartWithMonthlyHistory()
    {
        string controller = File.ReadAllText(FindFile("RadaTik", "Controllers", "ClientPortalController.TrafficUsage.cs"));
        Assert.Contains("GetCurrentMonthDailyAsync", controller);
        Assert.Contains("DailyChartJson", controller);
        Assert.Contains("ApplyRxSampleAsync", controller);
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
