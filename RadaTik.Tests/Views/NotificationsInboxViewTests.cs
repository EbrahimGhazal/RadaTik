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
        Assert.Contains("AcceptRequest", view);
        Assert.Contains("RejectRequest", view);
        Assert.Contains("WhenLabel", view);
        Assert.Contains("ntf-chips--when", view);
        Assert.Contains("asp-route-when", view);
        Assert.Contains("notifications-inbox.js", view);
        Assert.Contains("data-ntf-inbox", view);
        Assert.Contains("when", pager);
    }

    [Fact]
    public void EmployeeAndClientNotificationPages_HavePagingSearchAndDateFilters()
    {
        string employee = File.ReadAllText(Find("Areas", "CompanyEmployee", "Views", "Notifications", "Index.cshtml"));
        string client = File.ReadAllText(Find("Areas", "ClientPortal", "Views", "ClientPortal", "Notifications.cshtml"));
        Assert.Contains("عدد السجلات", employee);
        Assert.Contains("name=\"q\"", employee);
        Assert.Contains("WhenLabel", employee);
        Assert.Contains("أنجز المهمة أولاً", employee);
        Assert.Contains("MarkReadSelected", employee);
        Assert.Contains("تحديد الصفحة", employee);
        Assert.Contains("notifications-inbox.js", employee);
        Assert.Contains("عدد السجلات", client);
        Assert.Contains("name=\"q\"", client);
        Assert.Contains("notify-pager", client);
        Assert.Contains("WhenLabel", client);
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
