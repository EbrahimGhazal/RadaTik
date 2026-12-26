using Xunit;

namespace RadaTik.Tests.Views;

public sealed class NotificationsInboxViewTests
{
    [Fact]
    public void CompanyAdminNotificationsIndex_HasSelectAllSortAndBulkMarkRead()
    {
        string view = File.ReadAllText(Find("Areas", "CompanyAdmin", "Views", "Notifications", "Index.cshtml"));
        string pager = File.ReadAllText(Find("Areas", "CompanyAdmin", "Views", "Notifications", "_InboxPager.cshtml"));
        Assert.Contains("ntf-select-all", view);
        Assert.Contains("MarkReadSelected", view);
        Assert.Contains("MarkAllRead", view);
        Assert.Contains("الأحدث أولاً", view);
        Assert.Contains("غير المقروءة أولاً", view);
        Assert.Contains("حسب النوع", view);
        Assert.Contains("عدد السجلات", view);
        Assert.Contains("name=\"pageSize\"", view);
        Assert.Contains("AllowedPageSizes", view);
        Assert.Contains("السابق", pager);
        Assert.Contains("التالي", pager);
        Assert.Contains("تحديد الصفحة", view);
        Assert.Contains("name=\"q\"", view);
        Assert.Contains("ntf-inbox--compact", view);
        Assert.Contains("_InboxPager", view);
        Assert.Contains("returnUrl", view);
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
        Assert.Contains("ViewData[\"ReturnUrl\"]", view);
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
