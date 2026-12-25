using RadaTik.Helpers;
using RadaTik.ViewModels.Receipts;
using Xunit;

namespace RadaTik.Tests.Helpers;

public sealed class SystemAdminReceiptsIndexTests
{
    [Fact]
    public void Build_PagesFilteredRowsAndKeepsTotalsOnTheFullMatch()
    {
        var rows = Enumerable.Range(1, 30).Select(i => new ReceiptRowViewModel
        {
            SourceType = i % 3 == 0 ? ReceiptSourceType.CollectionPointTopUp : ReceiptSourceType.CompanyTopUp,
            SourceId = i,
            ApprovedAt = new DateTime(2026, 12, 1).AddHours(i),
            PartyName = i % 3 == 0 ? "نقطة الشام" : "شركة النور",
            PaymentMethod = i % 2 == 0 ? "شام كاش" : "نقداً",
            AmountSYP = 1000 * i,
            ReferenceNumber = $"REF-{i}"
        });

        SystemAdminReceiptsPageResult page = SystemAdminReceiptsIndex.Build(rows, query: null, source: "company", method: null, page: 2, pageSize: 10);

        Assert.Equal(20, page.CompanyCount);
        Assert.Equal(10, page.CollectionCount);
        Assert.Equal(20, page.MatchedCount);
        Assert.Equal(2, page.Page);
        Assert.Equal(2, page.TotalPages);
        Assert.Equal(10, page.PageItems.Count);
        Assert.Equal(14, page.PageItems[0].SourceId);
        Assert.Equal(page.Filtered.Sum(x => x.AmountSYP), page.TotalSYP);
        Assert.DoesNotContain(page.PageItems, x => x.SourceType == ReceiptSourceType.CollectionPointTopUp);
    }

    [Fact]
    public void Build_SearchAndMethodFilterResetOutOfRangePage()
    {
        var rows = new[]
        {
            Row(1, "شركة النور", "نقداً", "REF-1"),
            Row(2, "شركة الفجر", "شام كاش", "ABC-9"),
            Row(3, "نقطة الشام", "نقداً", "REF-3", ReceiptSourceType.CollectionPointTopUp)
        };

        SystemAdminReceiptsPageResult page = SystemAdminReceiptsIndex.Build(rows, query: "الفجر", source: null, method: "شام كاش", page: 9, pageSize: 25);

        Assert.Equal(1, page.MatchedCount);
        Assert.Equal(1, page.Page);
        Assert.Equal(1, page.TotalPages);
        Assert.Equal(2, page.PageItems[0].SourceId);
        Assert.Contains("شام كاش", page.Methods);
    }

    [Fact]
    public void NormalizeReceiptUrl_MakesRelativeUploadPathsAbsolute()
    {
        Assert.Equal("/uploads/receipts/a.png", SystemAdminReceiptsIndex.NormalizeReceiptUrl("uploads/receipts/a.png"));
        Assert.Equal("/uploads/receipts/a.png", SystemAdminReceiptsIndex.NormalizeReceiptUrl("~/uploads/receipts/a.png"));
        Assert.Equal("https://cdn.example/a.png", SystemAdminReceiptsIndex.NormalizeReceiptUrl("https://cdn.example/a.png"));
    }

    private static ReceiptRowViewModel Row(
        int id,
        string party,
        string method,
        string reference,
        ReceiptSourceType sourceType = ReceiptSourceType.CompanyTopUp) => new()
    {
        SourceType = sourceType,
        SourceId = id,
        ApprovedAt = new DateTime(2026, 12, 21, 10, id, 0),
        PartyName = party,
        PaymentMethod = method,
        ReferenceNumber = reference,
        AmountSYP = 5000
    };
}
