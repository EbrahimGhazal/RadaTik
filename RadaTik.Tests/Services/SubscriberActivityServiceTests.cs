using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class SubscriberActivityServiceTests
{
    [Fact]
    public async Task AppLoginLogout_TracksOpenAndClosedSessions()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "N" });
        db.Clients.Add(MakeClient(5, 1, "c5"));
        await db.SaveChangesAsync();

        SubscriberActivityService sut = new(db);
        await sut.RecordAppLoginAsync(5, "u1", "web", "1.2.3.4", "UA");
        SubscriberActivitySummary open = await sut.GetSummaryAsync(5, null);
        Assert.True(open.IsAppOnline);
        Assert.Equal(1, open.AppActiveDays);
        Assert.True(open.AppHours >= 0);

        await sut.RecordAppLogoutAsync(5, "u1");
        SubscriberActivitySummary closed = await sut.GetSummaryAsync(5, null);
        Assert.False(closed.IsAppOnline);
        Assert.Single(closed.RecentSessions);
        Assert.False(closed.RecentSessions[0].IsOpen);
        Assert.Equal("خروج", closed.RecentSessions[0].EndReason);
    }

    [Fact]
    public async Task SyncInternetPresence_OpensAndClosesSessions()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Networks.Add(new Network { Id = 1, Name = "N" });
        db.Clients.AddRange(MakeClient(10, 1, "a"), MakeClient(11, 1, "b"));
        await db.SaveChangesAsync();

        SubscriberActivityService sut = new(db);
        await sut.SyncInternetPresenceAsync(
            [10, 11],
            new Dictionary<int, HashSet<int>> { [10] = [7] });

        Assert.True((await sut.GetSummaryAsync(10, null)).IsInternetOnline);
        Assert.False((await sut.GetSummaryAsync(11, null)).IsInternetOnline);

        await sut.SyncInternetPresenceAsync(
            [10, 11],
            new Dictionary<int, HashSet<int>> { [11] = [7] });

        Assert.False((await sut.GetSummaryAsync(10, null)).IsInternetOnline);
        Assert.True((await sut.GetSummaryAsync(11, null)).IsInternetOnline);

        List<SubscriberActivitySession> rows = await db.SubscriberActivitySessions
            .OrderBy(s => s.Id)
            .ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.NotNull(rows[0].EndedAtUtc);
        Assert.Null(rows[1].EndedAtUtc);
    }

    [Fact]
    public void FormatHoursLabel_UsesDaysHoursMinutes()
    {
        Assert.Equal("2ي 1س", SubscriberActivityService.FormatHoursLabel(49));
        Assert.Equal("3س 30د", SubscriberActivityService.FormatHoursLabel(3.5));
        Assert.Equal("15د", SubscriberActivityService.FormatHoursLabel(0.25));
    }

    [Fact]
    public void BuildPresenceStrip_FillsOfflineGapsAroundOnlineSessions()
    {
        DateTime start = new(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc);
        DateTime end = start.AddDays(1);
        List<SubscriberActivitySession> sessions =
        [
            new()
            {
                ClientId = 1,
                Channel = SubscriberActivityChannel.Internet,
                StartedAtUtc = start.AddHours(6),
                EndedAtUtc = start.AddHours(10)
            },
            new()
            {
                ClientId = 1,
                Channel = SubscriberActivityChannel.Internet,
                StartedAtUtc = start.AddHours(18),
                EndedAtUtc = null
            }
        ];

        IReadOnlyList<SubscriberPresenceStripSegment> strip =
            SubscriberActivityService.BuildPresenceStrip(
                sessions,
                SubscriberActivityChannel.Internet,
                start,
                end);

        Assert.Equal(4, strip.Count);
        Assert.False(strip[0].IsOnline);
        Assert.True(strip[1].IsOnline);
        Assert.False(strip[2].IsOnline);
        Assert.True(strip[3].IsOnline);
        Assert.All(strip, s => Assert.False(s.IsFuture));
        Assert.Equal(start.AddHours(18), strip[3].StartUtc);
        Assert.Equal(end, strip[3].EndUtc);
        Assert.InRange(strip.Sum(s => s.PercentOfWindow), 99.9, 100.1);
    }

    [Fact]
    public void BuildPresenceStrip_AllOffline_WhenNoSessions()
    {
        DateTime start = new(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc);
        DateTime end = start.AddHours(12);
        IReadOnlyList<SubscriberPresenceStripSegment> strip =
            SubscriberActivityService.BuildPresenceStrip(
                [],
                SubscriberActivityChannel.Internet,
                start,
                end);

        Assert.Single(strip);
        Assert.False(strip[0].IsOnline);
        Assert.False(strip[0].IsFuture);
        Assert.Equal(100, strip[0].PercentOfWindow);
    }

    [Fact]
    public void BuildPresenceStrip_MarksRemainingDayAsFutureGray()
    {
        DateTime start = new(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        DateTime end = start.AddDays(1);
        DateTime now = start.AddHours(10);
        List<SubscriberActivitySession> sessions =
        [
            new()
            {
                ClientId = 1,
                Channel = SubscriberActivityChannel.Internet,
                StartedAtUtc = start.AddHours(2),
                EndedAtUtc = start.AddHours(4)
            }
        ];

        IReadOnlyList<SubscriberPresenceStripSegment> strip =
            SubscriberActivityService.BuildPresenceStrip(
                sessions,
                SubscriberActivityChannel.Internet,
                start,
                end,
                elapsedUntilUtc: now);

        Assert.Equal(4, strip.Count);
        Assert.False(strip[0].IsOnline);
        Assert.False(strip[0].IsFuture);
        Assert.True(strip[1].IsOnline);
        Assert.False(strip[2].IsOnline);
        Assert.True(strip[3].IsFuture);
        Assert.Equal(now, strip[3].StartUtc);
        Assert.Equal(end, strip[3].EndUtc);
        Assert.InRange(strip.Sum(s => s.PercentOfWindow), 99.9, 100.1);
    }

    [Fact]
    public void PresenceFilter_ResolvesDayMonthAndRange_InDamascusLocalCalendar()
    {
        DateTime now = new(2026, 10, 31, 15, 0, 0, DateTimeKind.Utc);

        SubscriberPresenceFilter.ResolvedWindow day = SubscriberPresenceFilter.Resolve(
            "day",
            new DateOnly(2026, 10, 30),
            null,
            null,
            null,
            now);
        Assert.Equal("day", day.Mode);
        Assert.Equal(SubscriberPresenceFilter.DamascusDateToUtc(new DateOnly(2026, 10, 30)), day.StartUtc);
        Assert.Equal(SubscriberPresenceFilter.DamascusDateToUtc(new DateOnly(2026, 10, 31)), day.EndUtc);
        Assert.Equal(day.EndUtc, day.ActivityEndUtc);

        SubscriberPresenceFilter.ResolvedWindow today = SubscriberPresenceFilter.Resolve(
            "day",
            new DateOnly(2026, 10, 31),
            null,
            null,
            null,
            now);
        Assert.Equal(SubscriberPresenceFilter.DamascusDateToUtc(new DateOnly(2026, 10, 31)), today.StartUtc);
        Assert.Equal(SubscriberPresenceFilter.DamascusDateToUtc(new DateOnly(2026, 11, 1)), today.EndUtc);
        Assert.Equal(now, today.ActivityEndUtc);

        SubscriberPresenceFilter.ResolvedWindow month = SubscriberPresenceFilter.Resolve(
            "month",
            null,
            "2026-09",
            null,
            null,
            now);
        Assert.Equal("month", month.Mode);
        Assert.Equal(SubscriberPresenceFilter.DamascusDateToUtc(new DateOnly(2026, 9, 1)), month.StartUtc);
        Assert.Equal(SubscriberPresenceFilter.DamascusDateToUtc(new DateOnly(2026, 10, 1)), month.EndUtc);

        SubscriberPresenceFilter.ResolvedWindow currentMonth = SubscriberPresenceFilter.Resolve(
            "month",
            null,
            "2026-10",
            null,
            null,
            now);
        Assert.Equal(SubscriberPresenceFilter.DamascusDateToUtc(new DateOnly(2026, 10, 1)), currentMonth.StartUtc);
        Assert.Equal(SubscriberPresenceFilter.DamascusDateToUtc(new DateOnly(2026, 11, 1)), currentMonth.EndUtc);
        Assert.Equal(now, currentMonth.ActivityEndUtc);

        SubscriberPresenceFilter.ResolvedWindow range = SubscriberPresenceFilter.Resolve(
            "range",
            null,
            null,
            new DateOnly(2026, 10, 1),
            new DateOnly(2026, 10, 10),
            now);
        Assert.Equal("range", range.Mode);
        Assert.Equal(SubscriberPresenceFilter.DamascusDateToUtc(new DateOnly(2026, 10, 1)), range.StartUtc);
        Assert.Equal(SubscriberPresenceFilter.DamascusDateToUtc(new DateOnly(2026, 10, 11)), range.EndUtc);
    }

    private static Client MakeClient(int id, int networkId, string userName) => new()
    {
        Id = id,
        Name = userName,
        NetworkId = networkId,
        UserName = userName,
        Password = "x",
        PhoneNumber = "000",
        SID = "SID-" + id,
        IsActive = true
    };

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
