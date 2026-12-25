using Xunit;

namespace RadaTik.Tests.Views;

public sealed class ClientPortalHomeUsageViewTests
{
    [Fact]
    public void HomeUsage_ShowsClearDailyValuesAndBackgroundSamplingCopy()
    {
        string view = File.ReadAllText(FindFile("RadaTik", "Areas", "ClientPortal", "Views", "ClientPortal", "Index.cshtml"));
        Assert.Contains("cp-home__days", view);
        Assert.Contains("يُحتسب تلقائياً حتى لو لم تفتح الحساب", view);
        Assert.Contains("day.Formatted", view);
        Assert.Contains("raw.formatted", view);

        string css = File.ReadAllText(FindFile("RadaTik", "wwwroot", "areas", "ClientPortal", "css", "area.css"));
        Assert.Contains(".cp-home__days", css);
        Assert.Contains("font-variant-numeric: tabular-nums", css);

        string worker = File.ReadAllText(FindFile("RadaTik", "Services", "Traffic", "ClientDownloadUsageSamplerWorker.cs"));
        Assert.Contains("ClientDownloadUsageSampler", worker);

        string di = File.ReadAllText(FindFile("RadaTik", "ServiceRegistrationExtensions.cs"));
        Assert.Contains("ClientDownloadUsageSamplerWorker", di);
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
