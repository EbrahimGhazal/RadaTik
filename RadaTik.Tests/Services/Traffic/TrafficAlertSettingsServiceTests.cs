using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RadaTik.Data;
using RadaTik.Models;
using RadaTik.Services.Traffic;
using RadaTik.ViewModels.MikroTikServers;
using Xunit;

namespace RadaTik.Tests.Services.Traffic;

public sealed class TrafficAlertSettingsServiceTests
{
    [Fact]
    public async Task SaveAsync_PersistsServerAndInterfaceThresholds()
    {
        await using ApplicationDbContext db = CreateDb();
        db.MikroTikServers.Add(new MikroTikServer
        {
            Id = 3,
            Name = "Core",
            Host = "10.0.0.1",
            User = "admin",
            Pass = "x",
            NetworkId = 9,
            TrafficAlertEnabled = true,
        });
        MikroTikInterfaceCatalogEntry catalog = new()
        {
            MikroTikServerId = 3,
            NetworkId = 9,
            InterfaceName = "ether1",
            Type = "ether",
            Running = true,
        };
        db.MikroTikInterfaceCatalogEntries.Add(catalog);
        await db.SaveChangesAsync();

        TrafficAlertSettingsService sut = CreateSut(db);
        TrafficAlertSettingsSaveResult result = await sut.SaveAsync(new TrafficAlertSettingsViewModel
        {
            ServerId = 3,
            ServerAlertEnabled = true,
            ServerRxWarnMbps = 120,
            ServerTxWarnMbps = 60,
            Interfaces =
            [
                new InterfaceTrafficAlertRowViewModel
                {
                    CatalogEntryId = catalog.Id,
                    InterfaceName = "ether1",
                    AlertEnabled = true,
                    RxWarnMbps = 80,
                    TxWarnMbps = null,
                }
            ]
        }, networkId: 9);

        Assert.True(result.Succeeded, result.ErrorMessage);
        MikroTikServer server = Assert.Single(db.MikroTikServers);
        Assert.Equal(120, server.TrafficAlertRxWarnMbps);
        Assert.Equal(60, server.TrafficAlertTxWarnMbps);

        MikroTikInterfaceCatalogEntry iface = Assert.Single(db.MikroTikInterfaceCatalogEntries);
        Assert.True(iface.TrafficAlertEnabled);
        Assert.Equal(80, iface.TrafficAlertRxWarnMbps);
        Assert.Null(iface.TrafficAlertTxWarnMbps);
    }

    [Fact]
    public async Task GetAsync_ReturnsNullForForeignNetwork()
    {
        await using ApplicationDbContext db = CreateDb();
        db.MikroTikServers.Add(new MikroTikServer
        {
            Id = 3,
            Name = "Core",
            Host = "10.0.0.1",
            User = "admin",
            Pass = "x",
            NetworkId = 9,
        });
        await db.SaveChangesAsync();

        TrafficAlertSettingsViewModel? model = await CreateSut(db).GetAsync(3, networkId: 1);
        Assert.Null(model);
    }

    private static TrafficAlertSettingsService CreateSut(ApplicationDbContext db)
    {
        var options = new StaticOptionsMonitor(new TrafficAlertOptions
        {
            KpiThresholds = new TrafficKpiThresholdOptions
            {
                PeakRxWarnMbps = 150,
                PeakTxWarnMbps = 100,
            }
        });
        return new TrafficAlertSettingsService(db, new TrafficAlertThresholdPolicy(options));
    }

    private static ApplicationDbContext CreateDb()
    {
        DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options);
    }

    private sealed class StaticOptionsMonitor : IOptionsMonitor<TrafficAlertOptions>
    {
        public StaticOptionsMonitor(TrafficAlertOptions current) => CurrentValue = current;
        public TrafficAlertOptions CurrentValue { get; }
        public TrafficAlertOptions Get(string? name) => CurrentValue;
        public IDisposable OnChange(Action<TrafficAlertOptions, string?> listener) => NullDisposable.Instance;

        private sealed class NullDisposable : IDisposable
        {
            public static readonly NullDisposable Instance = new();
            public void Dispose() { }
        }
    }
}
