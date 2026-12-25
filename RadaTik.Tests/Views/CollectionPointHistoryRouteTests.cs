using Xunit;

namespace RadaTik.Tests.Views;

public sealed class CollectionPointHistoryRouteTests
{
    [Fact]
    public void DeskIndex_LinksHistoryViaNamedCollectionPointRoute()
    {
        string view = File.ReadAllText(FindFile(
            "RadaTik", "Areas", "CollectionPoint", "Views", "CollectionPoint", "Index.cshtml"));
        Assert.Contains("collectionPoint-actions", view);
        Assert.Contains("action = \"History\"", view);
        Assert.DoesNotContain("var historyUrl = Url.Action(\"History\")", view);
    }

    [Fact]
    public void Dashboard_RedirectsLegacyHistoryUrl()
    {
        string controller = File.ReadAllText(FindFile(
            "RadaTik", "Areas", "CollectionPoint", "Controllers", "DashboardController.cs"));
        Assert.Contains("public IActionResult History()", controller);
        Assert.Contains("RedirectToRoute(\"collectionPoint-actions\"", controller);
        Assert.Contains("action = \"History\"", controller);
    }

    [Fact]
    public void HistoryView_PrintTableHasRequiredColumnsAndTotals()
    {
        string view = File.ReadAllText(FindFile(
            "RadaTik", "Areas", "CollectionPoint", "Views", "CollectionPoint", "History.cshtml"));
        Assert.Contains("collection-point-history-print", view);
        Assert.Contains("cp-history-print-table", view);
        Assert.Contains("no-responsive-stack", view);
        Assert.Contains("name=\"from\"", view);
        Assert.Contains("name=\"to\"", view);
        Assert.Contains("تطبيق", view);
        Assert.Contains("تسلسل", view);
        Assert.Contains("الاسم الثلاثي", view);
        Assert.Contains("رقم الجوال", view);
        Assert.Contains("البروفايل (السرعة)", view);
        Assert.Contains("المبلغ المدفوع", view);
        Assert.Contains("تاريخ التسديد", view);
        Assert.Contains("اسم نقطة التحصيل", view);
        Assert.Contains("إجمالي بدون الضريبة", view);
        Assert.Contains("قيمة الضريبة", view);
        Assert.Contains("إجمالي بعد الضريبة", view);
        Assert.Contains("تاريخ ووقت الطباعة", view);
        Assert.Contains("صفحة ", view);
        Assert.Contains("display: table !important", view);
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
