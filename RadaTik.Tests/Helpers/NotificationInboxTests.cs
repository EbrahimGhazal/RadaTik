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
