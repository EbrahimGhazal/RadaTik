using RadaTik.Navigation;
using Xunit;

namespace RadaTik.Tests.Navigation;

public sealed class CompanySidebarCatalogOrderTests
{
    [Fact]
    public void AdminSections_FollowDailyOperationsBeforeSecondaryTools()
    {
        string[] titles = CompanySidebarCatalog.GetSections()
            .Where(section => section.Audience == NavAudience.Admin)
            .Select(section => section.Title ?? string.Empty)
            .ToArray();

        Assert.Equal(
            [
                "البداية",
                "المشتركون",
                "الطلبات والدعم",
                "الشبكة",
                "المالية",
                "التقارير",
                "الفريق",
                "الذكاء الاصطناعي",
                "نظام ERP",
                "خدمات إضافية",
                "الحساب والإعدادات"
            ],
            titles);
    }

    [Fact]
    public void AdminHome_KeepsOperationsHubSecondary()
    {
        NavSectionDef home = CompanySidebarCatalog.GetSections()
            .Single(section => section.Key == "home" && section.Audience == NavAudience.Admin);

        NavLinkDef operations = home.Entries
            .Select(entry => entry.Link)
            .Single(link => link?.Key == "admin-ops")!;

        Assert.False(operations.Featured);
        Assert.Contains("طابور اللوحة", operations.Hint);
    }
}
