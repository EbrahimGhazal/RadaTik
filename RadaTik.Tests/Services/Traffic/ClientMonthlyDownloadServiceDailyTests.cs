using Microsoft.EntityFrameworkCore;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services.Traffic;
using Xunit;

namespace RadaTik.Tests.Services.Traffic;

public sealed class ClientMonthlyDownloadServiceDailyTests
{
    [Fact]
    public async Task ApplyRxSamples_SecondSample_RecordsDailyDeltaWithoutPortalOpen()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Clients.Add(new Client
        {
            Id = 11,
            Name = "مشترك",
            SID = "11",
            UserName = "user11",
            Password = "x",
            PhoneNumber = "0999999999",
            ProfileId = 1,
        });
        await db.SaveChangesAsync();

        ClientMonthlyDownloadService sut = new(db);
        await sut.ApplyRxSamplesAsync([(11, 1_000_000)]);
        await sut.ApplyRxSamplesAsync([(11, 3_500_000)]);

        ClientCurrentMonthDailyUsage daily = await sut.GetCurrentMonthDailyAsync(11);
        Assert.Equal(2_500_000, daily.TodayBytes);
        Assert.Equal(2_500_000, daily.MeasuredMonthBytes);
        Assert.Contains(daily.Days, d => d.IsToday && d.DownloadBytes == 2_500_000);
    }

    [Fact]
    public async Task ApplyRxSamples_GapFromPreviousDay_DoesNotDumpIntoToday()
    {
        await using ApplicationDbContext db = CreateDb();
        db.Clients.Add(new Client
        {
            Id = 12,
            Name = "مشترك",
            SID = "12",
            UserName = "user12",
            Password = "x",
            PhoneNumber = "0999999998",
            ProfileId = 1,
        });
        string monthKey = ClientMonthlyDownloadPolicy.GetMonthKey(DateTime.UtcNow);
        db.ClientMonthlyDownloadUsages.Add(new ClientMonthlyDownloadUsage
        {
            ClientId = 12,
            MonthKey = monthKey,
            DownloadBytes = 8_000_000,
            LastObservedRxBytes = 1_000_000,
            LastObservedAtUtc = DateTime.UtcNow.AddDays(-2),
            CreatedAtUtc = DateTime.UtcNow.AddDays(-2),
            UpdatedAtUtc = DateTime.UtcNow.AddDays(-2),
        });
        await db.SaveChangesAsync();

        ClientMonthlyDownloadService sut = new(db);
        await sut.ApplyRxSamplesAsync([(12, 4_000_000)]);

        ClientCurrentMonthDailyUsage daily = await sut.GetCurrentMonthDailyAsync(12);
        Assert.Equal(0, daily.TodayBytes);
        Assert.Equal(11_000_000, daily.MonthBytes);
    }

    [Fact]
    public void HomeUsageViewModel_ExposesFormattedDailyRows()
    {
        ClientCurrentMonthDailyUsage daily = new()
        {
            MonthKey = "2026-12",
            MonthLabelAr = "كانون الأول 2026",
            MonthBytes = 3_000_000,
            TodayBytes = 1_000_000,
            AverageBytesPerDay = 1_500_000,
            DaysElapsed = 2,
            DaysInMonth = 31,
            MeasuredMonthBytes = 3_000_000,
            Days =
            [
                new ClientDailyDownloadPoint { DayKey = "2026-12-01", DayOfMonth = 1, DownloadBytes = 2_000_000 },
                new ClientDailyDownloadPoint { DayKey = "2026-12-02", DayOfMonth = 2, DownloadBytes = 1_000_000, IsToday = true },
                new ClientDailyDownloadPoint { DayKey = "2026-12-03", DayOfMonth = 3, DownloadBytes = 0 },
            ],
        };

        var vm = RadaTik.ViewModels.ClientPortal.ClientPortalHomeUsageViewModel.FromDaily(daily);
        Assert.Equal(2, vm.DayRows.Count);
        Assert.True(vm.DayRows[0].IsToday);
        Assert.True(vm.DayRows[0].HasUsage);
        Assert.False(string.IsNullOrWhiteSpace(vm.DayRows[0].Formatted));
        Assert.Equal(3, vm.DayFormatted.Count);
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new ApplicationDbContext(options);
    }
}
