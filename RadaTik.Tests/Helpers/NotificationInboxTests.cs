using RadaTik.Helpers;
using RadaTik.Models;
using Xunit;

namespace RadaTik.Tests.Helpers;

public sealed class NotificationInboxTests
{
    [Theory]
    [InlineData(null, NotificationInbox.SortNewest)]
    [InlineData("newest", NotificationInbox.SortNewest)]
    [InlineData("OLDEST", NotificationInbox.SortOldest)]
    [InlineData("unread", NotificationInbox.SortUnread)]
    [InlineData("type", NotificationInbox.SortType)]
    [InlineData("nope", NotificationInbox.SortNewest)]
    public void NormalizeSort_AcceptsKnownKeys(string? input, string expected)
    {
        Assert.Equal(expected, NotificationInbox.NormalizeSort(input));
    }

    [Theory]
    [InlineData(null, NotificationInbox.DefaultPageSize)]
    [InlineData(25, 25)]
    [InlineData(5, 5)]
    [InlineData(50, 50)]
    [InlineData(100, 100)]
    [InlineData(0, NotificationInbox.AllPageSize)]
    [InlineData(200, NotificationInbox.DefaultPageSize)]
    [InlineData(7, NotificationInbox.DefaultPageSize)]
    public void NormalizePageSize_AcceptsAllowedSizes(int? input, int expected)
    {
        Assert.Equal(expected, NotificationInbox.NormalizePageSize(input));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("  ", null)]
    [InlineData("  ريانة  ", "ريانة")]
    public void NormalizeQuery_TrimsAndDropsEmpty(string? input, string? expected)
    {
        Assert.Equal(expected, NotificationInbox.NormalizeQuery(input));
    }

    [Theory]
    [InlineData(null, NotificationInbox.WhenAll)]
    [InlineData("today", NotificationInbox.WhenToday)]
    [InlineData("7D", NotificationInbox.When7Days)]
    [InlineData("30d", NotificationInbox.When30Days)]
    [InlineData("nope", NotificationInbox.WhenAll)]
    public void NormalizeWhen_AcceptsKnownKeys(string? input, string expected)
    {
        Assert.Equal(expected, NotificationInbox.NormalizeWhen(input));
    }

    [Fact]
    public void ResolveWhenStartUtc_UsesDamascusDayBoundary()
    {
        DateTime utcNow = new(2026, 12, 26, 10, 0, 0, DateTimeKind.Utc);
        DateTime? todayStart = NotificationInbox.ResolveWhenStartUtc("today", utcNow);
        DateTime? weekStart = NotificationInbox.ResolveWhenStartUtc("7d", utcNow);

        Assert.NotNull(todayStart);
        Assert.NotNull(weekStart);
        Assert.True(weekStart < todayStart);
        Assert.Null(NotificationInbox.ResolveWhenStartUtc("all", utcNow));
        Assert.Equal("اليوم", NotificationInbox.WhenLabel("today"));
    }

    [Fact]
    public void PrefsCookie_RoundTripsPageSizeAndSort()
    {
        string cookie = NotificationInbox.WritePrefs(50, "oldest");
        (int pageSize, string sort) = NotificationInbox.ReadPrefs(cookie);

        Assert.Equal(50, pageSize);
        Assert.Equal(NotificationInbox.SortOldest, sort);
        Assert.Equal((NotificationInbox.DefaultPageSize, NotificationInbox.SortNewest), NotificationInbox.ReadPrefs(null));
    }

    [Fact]
    public void NormalizeQuery_CapsLongText()
    {
        string raw = new string('س', NotificationInbox.MaxQueryLength + 12);
        Assert.Equal(NotificationInbox.MaxQueryLength, NotificationInbox.NormalizeQuery(raw)!.Length);
    }

    [Fact]
    public void TotalPages_AndRange_FollowSelectedPageSize()
    {
        Assert.Equal(1, NotificationInbox.TotalPages(0, 25));
        Assert.Equal(4, NotificationInbox.TotalPages(80, 25));
        Assert.Equal(1, NotificationInbox.TotalPages(80, NotificationInbox.AllPageSize));
        Assert.Equal(3, NotificationInbox.NormalizePage(9, 3));
        Assert.Equal(26, NotificationInbox.RangeStart(2, 25, 25));
        Assert.Equal(50, NotificationInbox.RangeEnd(2, 25, 25));
        Assert.Equal(1, NotificationInbox.RangeStart(1, NotificationInbox.AllPageSize, 40));
        Assert.Equal(40, NotificationInbox.RangeEnd(1, NotificationInbox.AllPageSize, 40));
        Assert.True(NotificationInbox.GroupsByType("type"));
        Assert.False(NotificationInbox.GroupsByDay("type"));
    }

    [Fact]
    public void ApplySort_UnreadFirst_PutsUnreadAheadOfNewerRead()
    {
        DateTime now = new(2026, 10, 8, 12, 0, 0);
        UserNotification[] items =
        [
            new() { Id = 1, IsRead = true, CreatedAt = now, Type = NotificationType.ClientTopUpSubmitted },
            new() { Id = 2, IsRead = false, CreatedAt = now.AddMinutes(-5), Type = NotificationType.TrafficThresholdExceeded },
            new() { Id = 3, IsRead = false, CreatedAt = now, Type = NotificationType.MaintenanceRequestSubmitted }
        ];

        int[] ids = NotificationInbox.ApplySort(items.AsQueryable(), "unread").Select(n => n.Id).ToArray();

        Assert.Equal([3, 2, 1], ids);
    }

    [Fact]
    public void ApplySort_ByType_ThenNewest()
    {
        DateTime now = new(2026, 10, 8, 12, 0, 0);
        UserNotification[] items =
        [
            new() { Id = 1, CreatedAt = now, Type = NotificationType.TrafficThresholdExceeded },
            new() { Id = 2, CreatedAt = now.AddHours(-1), Type = NotificationType.MaintenanceRequestSubmitted },
            new() { Id = 3, CreatedAt = now, Type = NotificationType.MaintenanceRequestSubmitted }
        ];

        int[] ids = NotificationInbox.ApplySort(items.AsQueryable(), "type").Select(n => n.Id).ToArray();

        Assert.Equal([3, 2, 1], ids);
    }

    [Fact]
    public void FormatWhen_UsesDamascusClock()
    {
        DateTime utcNow = new(2026, 10, 8, 16, 30, 0, DateTimeKind.Utc);

        Assert.Equal("قبل 30 د", NotificationInbox.FormatWhen(new DateTime(2026, 10, 8, 16, 0, 0), utcNow));
        Assert.Equal("اليوم 13:00", NotificationInbox.FormatWhen(new DateTime(2026, 10, 8, 10, 0, 0), utcNow));
        Assert.Equal("أمس 23:00", NotificationInbox.FormatWhen(new DateTime(2026, 10, 7, 20, 0, 0), utcNow));
        Assert.Equal("اليوم", NotificationInbox.DayGroupLabel(new DateTime(2026, 10, 8, 10, 0, 0), utcNow));
    }

    [Fact]
    public void BuildClientTopUpMessage_IncludesNameIdAndAmount()
    {
        string message = NotificationInbox.BuildClientTopUpMessage(
            846,
            "ريانة اسبر",
            1010m,
            "مدير الشبكة",
            "Ebrahim Ghazal");

        Assert.Contains("ريانة اسبر", message);
        Assert.Contains("#846", message);
        Assert.Contains("1,010", message);
    }

    [Fact]
    public void HighlightMessageHtml_ColorsNameIdAndAmount()
    {
        string raw = "تمت تغذية رصيد المشترك #846 بمبلغ 1,010 ل.س عبر مدير الشبكة.";
        string html = NotificationInbox.HighlightMessageHtml(raw, "ريانة اسبر");

        Assert.Contains("ntf-hl--name", html);
        Assert.Contains("ريانة اسبر", html);
        Assert.Contains("ntf-hl--id", html);
        Assert.Contains("#846", html);
        Assert.Contains("ntf-hl--amount", html);
        Assert.Contains("1,010", html);
    }
}
