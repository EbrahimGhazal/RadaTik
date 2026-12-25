using Xunit;

namespace RadaTik.Tests.Views;

public sealed class NotificationsInboxViewTests
{
    [Fact]
    public void CompanyAdminNotificationsIndex_HasSelectAllSortAndBulkMarkRead()
    {
        string view = File.ReadAllText(Find("Areas", "CompanyAdmin", "Views", "Notifications", "Index.cshtml"));
        Assert.Contains("ntf-select-all", view);
        Assert.Contains("MarkReadSelected", view);
        Assert.Contains("MarkAllRead", view);
        Assert.Contains("الأحدث أولاً", view);
        Assert.Contains("غير المقروءة أولاً", view);
        Assert.Contains("حسب النوع", view);
        Assert.Contains("notifications-inbox.css", view);
    }

    [Fact]
    public void CompanyAdminNotificationsDetails_HasAcceptAndRejectRequestActions()
    {
        string view = File.ReadAllText(Find("Areas", "CompanyAdmin", "Views", "Notifications", "Details.cshtml"));
        Assert.Contains("AcceptRequest", view);
        Assert.Contains("RejectRequest", view);
        Assert.Contains("CanAcceptRequest", view);
        Assert.Contains("ShowActionTriad", view);
        Assert.Contains("قبول", view);
        Assert.Contains("رفض", view);
        Assert.Contains("تفاصيل", view);
        Assert.Contains("ntf-triad", view);
        Assert.Contains("RequestDetails", view);
    }

    private static string Find(params string[] relativeParts)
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

        throw new FileNotFoundException(Path.Combine(relativeParts));
    }
}
