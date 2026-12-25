using Xunit;

namespace RadaTik.Tests.Views;

public sealed class CollectionPointsCompanyIndexViewTests
{
    [Fact]
    public void CompanyCollectionPointsIndex_UsesPaymentsReportViewModel()
    {
        string view = File.ReadAllText(FindFile(
            "RadaTik", "Areas", "CompanyAdmin", "Views", "CollectionPoints", "Index.cshtml"));

        Assert.Contains(
            "@model RadaTik.ViewModels.CollectionPoints.CollectionPointPaymentsReportViewModel",
            view);
        Assert.DoesNotContain("@model List<RadaTik.Models.CollectionPointAccount>", view);
        Assert.Contains("Url.Action(\"Accounts\")", view);
    }

    [Fact]
    public void CompanyCollectionPointsAccounts_UsesAccountListModel()
    {
        string view = File.ReadAllText(FindFile(
            "RadaTik", "Areas", "CompanyAdmin", "Views", "CollectionPoints", "Accounts.cshtml"));

        Assert.Contains("@model List<RadaTik.Models.CollectionPointAccount>", view);
        Assert.Contains("أرصدة نقاط التحصيل", view);
    }

    private static string FindFile(params string[] parts)
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir != null)
        {
            string candidate = Path.Combine(new[] { dir.FullName }.Concat(parts).ToArray());
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new FileNotFoundException(string.Join(Path.DirectorySeparatorChar, parts));
    }
}
