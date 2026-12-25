using Xunit;

namespace RadaTik.Tests.Views;

public sealed class CollectionPointSearchClientsViewTests
{
    [Fact]
    public void DashboardSearchCallsCollectionPointSearchClientsAction()
    {
        string view = File.ReadAllText(FindFile("RadaTik", "Areas", "CollectionPoint", "Views", "CollectionPoint", "Index.cshtml"));
        Assert.Contains("Url.Action(\"SearchClients\", \"CollectionPoint\"", view);
        Assert.Contains("area = \"CollectionPoint\"", view);
        Assert.Contains("Array.isArray(payload)", view);
        Assert.Contains("Accept': 'application/json'", view);
        Assert.Contains("collect-client-card", view);
        Assert.Contains("searchResults", view);
        Assert.Contains("collection-point-search-cards.css", view);
        Assert.Contains("isRenewedThisMonth", view);
        Assert.Contains("مجدّد هذا الشهر", view);
        Assert.Contains("الأشهر غير المجددة", view);
        Assert.Contains("isLiveConnected", view);
        Assert.Contains("liveConnectionLabel", view);
        Assert.Contains("accountEnabled", view);
        Assert.Contains("unrenewedMonthNames", view);
        Assert.Contains("lastRenewalDate", view);
        Assert.Contains("isPlatformWide", view);
        Assert.Contains("اكتب 3 أحرف على الأقل للبحث", view);
        Assert.DoesNotContain("searchResultsBody", view);
    }

    [Fact]
    public void CollectionPointSearchCardsCss_UsesSubscriberCards()
    {
        string css = File.ReadAllText(FindFile("RadaTik", "wwwroot", "css", "collection-point-search-cards.css"));
        Assert.Contains(".collect-client-card", css);
        Assert.Contains(".collect-client-card__due-amount", css);
        Assert.Contains(".collect-client-card__renewed", css);
        Assert.Contains(".collect-client-card__pill", css);
        Assert.Contains("position: sticky", css);
        Assert.Contains("grid-template-columns: repeat(2, minmax(0, 1fr))", css);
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

        throw new FileNotFoundException("لم يتم العثور على ملف لوحة نقطة التحصيل: " + Path.Combine(relativeParts));
    }
}
