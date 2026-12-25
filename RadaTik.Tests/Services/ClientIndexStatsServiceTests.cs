using RadaTik.Services.Clients;
using Xunit;

namespace RadaTik.Tests.Services;

public sealed class ClientIndexStatsServiceTests
{
    private readonly ClientIndexStatsService _sut = new();

    [Fact]
    public void Build_CountsStatusVipDuplicateAndMonth()
    {
        DateTime startOfMonth = new(2026, 12, 1);
        List<ClientIndexLightRow> rows =
        [
            Row(1, active: true, vip: true, created: new DateTime(2026, 12, 2), download: 4),
            Row(2, active: false, vip: false, created: new DateTime(2026, 11, 2), download: 2),
            Row(3, active: true, vip: false, created: new DateTime(2026, 12, 10), download: 8, duplicate: true)
        ];

        ClientIndexListStats stats = _sut.Build(
            rows,
            new HashSet<int> { 1 },
            new HashSet<int> { 1 },
            connectionsReady: true,
            offlineUtcNow: new DateTime(2026, 12, 24, 0, 0, 0, DateTimeKind.Utc),
            startOfMonth);

        Assert.Equal(3, stats.TotalClients);
        Assert.Equal(2, stats.ActiveClients);
        Assert.Equal(1, stats.InactiveClients);
        Assert.Equal(2, stats.DuplicateClients);
        Assert.Equal(1, stats.VipClients);
        Assert.Equal(2, stats.NewThisMonthClients);
        Assert.Equal(1, stats.ConnectedActiveClients);
        Assert.Equal(1, stats.DisconnectedActiveClients);
        Assert.Equal(14, stats.TotalDownloadSpeed);
        Assert.Equal(67, stats.ActivePercent);
        Assert.Equal(4.7, stats.AverageDownloadSpeed);
    }

    [Fact]
    public void Build_ReadsSpeedFromProfileNameWhenMbpsMissing()
    {
        ClientIndexListStats stats = _sut.Build(
            [Row(9, active: true, vip: false, created: DateTime.UtcNow, download: 0, profile: "6Mbps")],
            new HashSet<int>(),
            new HashSet<int>(),
            connectionsReady: false,
            offlineUtcNow: DateTime.UtcNow,
            startOfMonth: new DateTime(2026, 12, 1));

        Assert.Equal(6, stats.TotalDownloadSpeed);
        Assert.Equal(6, stats.TotalUploadSpeed);
        Assert.Equal(0, stats.OfflineOver1Clients);
    }

    [Fact]
    public void Build_CountsOfflineBucketsOnlyWhenConnectionsAreReady()
    {
        DateTime now = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);
        List<ClientIndexLightRow> rows =
        [
            Row(1, active: true, vip: false, created: now, download: 4, lastSeen: now.AddDays(-4)),
            Row(2, active: true, vip: false, created: now, download: 4, lastSeen: null)
        ];

        ClientIndexListStats ready = _sut.Build(rows, new HashSet<int>(), new HashSet<int>(), true, now, new DateTime(2026, 12, 1));
        ClientIndexListStats pending = _sut.Build(rows, new HashSet<int>(), new HashSet<int>(), false, now, new DateTime(2026, 12, 1));

        Assert.Equal(1, ready.OfflineOver3Clients);
        Assert.Equal(1, ready.OfflineUnknownClients);
        Assert.Equal(0, pending.OfflineOver3Clients);
        Assert.Equal(0, pending.OfflineUnknownClients);
    }

    private static ClientIndexLightRow Row(
        int id,
        bool active,
        bool vip,
        DateTime created,
        decimal download,
        bool duplicate = false,
        string? profile = null,
        DateTime? lastSeen = null) =>
        new()
        {
            Id = id,
            IsActive = active,
            IsVip = vip,
            IsCrossServerDuplicate = duplicate,
            CreatedDate = created,
            DownloadMbps = download,
            UploadMbps = download,
            ProfileName = profile,
            LastSeenOnlineUtc = lastSeen
        };
}
