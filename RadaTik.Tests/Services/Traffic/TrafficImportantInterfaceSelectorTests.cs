using RadaTik.Dtos.Traffic;
using RadaTik.Services.Traffic;
using Xunit;

namespace RadaTik.Tests.Services.Traffic;

public sealed class TrafficImportantInterfaceSelectorTests
{
    [Fact]
    public void Select_Prefers_Uplink_And_Alert_Targets_Within_Cap()
    {
        List<InterfaceTrafficLineDto> interfaces =
        [
            new() { Name = "ether1", Type = "ether", Running = true, RxBps = 10, TxBps = 5 },
            new() { Name = "bridge", Type = "bridge", Running = true, RxBps = 100, TxBps = 80 },
            new() { Name = "vlan100", Type = "vlan", Running = true, RxBps = 50, TxBps = 40 },
            new() { Name = "vlan200", Type = "vlan", Running = true, RxBps = 1, TxBps = 1 },
            new() { Name = "<pppoe-user1>", Type = "pppoe-in", Running = true, RxBps = 999, TxBps = 999 },
        ];

        HashSet<string> alerts = new(StringComparer.OrdinalIgnoreCase) { "vlan200" };

        IReadOnlyList<InterfaceTrafficLineDto> selected = TrafficImportantInterfaceSelector.Select(
            interfaces,
            alerts,
            maxPerServer: 3);

        Assert.DoesNotContain(selected, i => i.Name.Contains("pppoe", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(selected, i => i.Name == "ether1"); // suggested uplink
        Assert.Contains(selected, i => i.Name == "vlan200"); // alert target
        Assert.True(selected.Count <= 3);
    }

    [Fact]
    public void ResolveServerTotals_Uses_Uplink_Not_Sum_Of_All()
    {
        List<InterfaceTrafficLineDto> all =
        [
            new() { Name = "ether1", Type = "ether", Running = true, RxBps = 100, TxBps = 20 },
            new() { Name = "bridge", Type = "bridge", Running = true, RxBps = 100, TxBps = 20 },
        ];
        IReadOnlyList<InterfaceTrafficLineDto> important = TrafficImportantInterfaceSelector.Select(all);

        (double rx, double tx, int count) = TrafficImportantInterfaceSelector.ResolveServerTotals(all, important);

        Assert.Equal(100, rx);
        Assert.Equal(20, tx);
        Assert.True(count >= 1);
    }
}
